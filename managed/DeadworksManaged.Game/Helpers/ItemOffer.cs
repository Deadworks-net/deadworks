using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using DeadworksManaged.Api;

namespace DeadworksManaged.Game;

/// <summary>Item cards a player is choosing from. Open one with <see cref="ItemOfferExtensions.OfferItems"/>.</summary>
public sealed class ItemOffer {
	/// <summary>The most items one offer can hold.</summary>
	public const int MaxItems = 3;

	private const string BrokerModifier = "modifier_christmas_broker";
	private const uint SubclassHashSeed = 0x31415926;
	private const int BrokerTiers = 4;

	private static readonly List<ItemOffer> _open = [];

	private readonly Action<string>? _onPicked;
	private readonly Action? _onSkipped;
	private readonly AssemblyLoadContext? _owner;
	private readonly uint _roundId;
	private readonly bool _corrupted;

	private ItemOffer(CCitadelPlayerPawn pawn, string[] items, uint roundId, Action<string>? onPicked, Action? onSkipped, bool corrupted, AssemblyLoadContext? owner) {
		Pawn = pawn;
		Items = items;
		_roundId = roundId;
		_onPicked = onPicked;
		_onSkipped = onSkipped;
		_corrupted = corrupted;
		_owner = owner;
	}

	/// <summary>The hero the cards are offered to.</summary>
	public CCitadelPlayerPawn Pawn { get; }

	/// <summary>The items on the cards, without the ones the hero already owned.</summary>
	public IReadOnlyList<string> Items { get; }

	/// <summary>True until the player picks or skips, or the offer is replaced or cancelled.</summary>
	public bool IsOpen { get; private set; } = true;

	/// <summary>Closes the menu. Neither callback runs.</summary>
	public void Cancel() {
		if (!IsOpen) return;
		Forget();
		if (IsShowing()) Skip(Pawn);
	}

	internal static unsafe ItemOffer? Open(CCitadelPlayerPawn pawn, IEnumerable<string> items, Action<string>? onPicked, Action? onSkipped, bool corrupted, AssemblyLoadContext? owner) {
		var cards = Validate(items, ItemInfo.Exists).Where(item => !Owns(pawn, item)).ToArray();
		if (cards.Length == 0) return null;

		var round = pawn.Schema.m_ItemDraftRoundState;
		// Opening would throw away a Street Brawl draft.
		if (round.m_vecOptions.Any(option => option.m_eType != Schema.EItemDraftOptionType.Christmas)) return null;
		if (Broker(pawn, create: true) is not { } broker) return null;

		foreach (var replaced in _open.Where(offer => offer.Pawn == pawn).ToArray())
			replaced.Close();

		if (!RollCards(broker, round, cards.Length)) return null;

		// Tier 0 is free.
		broker.m_nOfferTier = 0;
		var options = round.m_vecOptions;
		for (int i = 0; i < options.Count; i++) {
			if (i < cards.Length) {
				var card = options[i].m_Item;
				card.m_unItemID = MurmurHash2.HashLowerCase(cards[i], SubclassHashSeed);
				if (corrupted) card.m_nUpgradeBits |= Schema.AbilityUpgradeBits_t.ABILITY_UPGRADE_BIT_CORRUPTED;
				else card.m_nUpgradeBits &= ~Schema.AbilityUpgradeBits_t.ABILITY_UPGRADE_BIT_CORRUPTED;
			} else {
				options[i].m_bHasBeenDrafted = true;
			}
		}

		var offer = new ItemOffer(pawn, cards, round.m_nID, onPicked, onSkipped, corrupted, owner);
		_open.Add(offer);
		return offer;
	}

	internal static string[] Validate(IEnumerable<string> items, Func<string, bool> exists) {
		var cards = items.Distinct().ToArray();
		if (cards.Length is 0 or > MaxItems)
			throw new ArgumentException($"An offer holds 1 to {MaxItems} different items, not {cards.Length}.", nameof(items));
		if (cards.FirstOrDefault(item => !exists(item)) is { } unknown)
			throw new ArgumentException($"No item is named \"{unknown}\".", nameof(items));
		return cards;
	}

	// A tier rolls fewer cards when the hero owns most of its items.
	private static unsafe bool RollCards(Schema.CCitadel_Modifier_ChristmasBroker broker, Schema.ItemDraftRoundState_t round, int needed) {
		for (byte tier = 1; tier <= BrokerTiers; tier++) {
			if (NativeInterop.BrokerOffer((void*)broker.Handle, tier) == 0) return false;
			if (round.m_vecOptions.Count >= needed) return true;
		}
		NativeInterop.BrokerSkip((void*)broker.Handle);
		return false;
	}

	private static Schema.CCitadel_Modifier_ChristmasBroker? Broker(CCitadelPlayerPawn pawn, bool create) {
		var modifier = pawn.ModifierProp?.Modifiers.FirstOrDefault(m => m.SubclassVData?.Name == BrokerModifier);
		if (modifier == null && create) {
			using var kv = new KeyValues3();
			kv.SetFloat("duration", -1);
			modifier = pawn.AddModifier(BrokerModifier, kv);
		}
		return modifier?.AsSchema<Schema.CCitadel_Modifier_ChristmasBroker>();
	}

	private static unsafe void Skip(CCitadelPlayerPawn pawn) {
		if (Broker(pawn, create: false) is { } broker) NativeInterop.BrokerSkip((void*)broker.Handle);
	}

	private static bool Owns(CCitadelPlayerPawn pawn, string item) => pawn.AbilityComponent.FindAbilityByName(item) != null;

	// The game corrupts every Broker pick that has a corrupted version.
	private static void RemoveCorruption(CCitadelPlayerPawn pawn, string item) {
		const int corrupted = (int)Schema.AbilityUpgradeBits_t.ABILITY_UPGRADE_BIT_CORRUPTED;
		if (pawn.AbilityComponent.FindAbilityByName(item) is { } ability && (ability.UpgradeBits & corrupted) != 0)
			ability.UpgradeBits &= ~corrupted;
	}

	private bool IsShowing() {
		if (!Pawn.IsValid) return false;
		var round = Pawn.Schema.m_ItemDraftRoundState;
		return round.m_nID == _roundId && round.m_vecOptions.Count > 0;
	}

	private void Forget() {
		IsOpen = false;
		_open.Remove(this);
	}

	private void Close() {
		Forget();
		if (!Pawn.IsValid) return;

		var picked = Items.FirstOrDefault(item => Owns(Pawn, item));
		if (picked != null && !_corrupted) RemoveCorruption(Pawn, picked);
		try {
			if (picked != null) _onPicked?.Invoke(picked);
			else _onSkipped?.Invoke();
		} catch (Exception ex) {
			Console.WriteLine($"[ItemOffer] {(picked != null ? "onPicked" : "onSkipped")} threw: {ex}");
		}
	}

	internal static void Tick() {
		if (_open.Count == 0) return;
		foreach (var offer in _open.ToArray())
			if (offer.IsOpen && !offer.IsShowing())
				offer.Close();
	}

	internal static void RemoveOwnedBy(AssemblyLoadContext context) {
		foreach (var offer in _open.Where(offer => offer._owner == context).ToArray())
			offer.Cancel();
	}

	internal static void Clear() {
		foreach (var offer in _open.ToArray())
			offer.Cancel();
	}
}

/// <summary>Offers item cards to a hero.</summary>
public static class ItemOfferExtensions {
	/// <summary>
	/// Lets the player choose one of up to three items for free, in the Christmas Broker's menu. Any shop item
	/// works. Items the hero already owns are left out.
	/// </summary>
	/// <remarks>
	/// Replaces any offer the hero has open, including the Broker's own. Only works while the game has the
	/// Christmas Broker.
	/// </remarks>
	/// <param name="pawn">The hero to offer the items to.</param>
	/// <param name="items">One to three item names, such as <see cref="ItemNames.upgrade_ability_power_shard"/>.</param>
	/// <param name="onPicked">Runs with the item's name once the hero has it.</param>
	/// <param name="onSkipped">Runs when the offer closes without a pick.</param>
	/// <param name="corrupted">Offers the corrupted version of items that have one: stronger, with a random downside.</param>
	/// <returns>The offer, or null if the hero owns every item, is in a Street Brawl draft, or the game has no Broker.</returns>
	/// <exception cref="ArgumentException">There are no items, more than three, or one that doesn't exist.</exception>
	/// <example>
	/// <code>
	/// pawn.OfferItems([ItemNames.upgrade_ability_power_shard, ItemNames.upgrade_health],
	///     onPicked: item => Chat.PrintToChat(player, $"You chose {item}"));
	/// </code>
	/// </example>
	[MethodImpl(MethodImplOptions.NoInlining)]
	public static ItemOffer? OfferItems(this CCitadelPlayerPawn pawn, IEnumerable<string> items, Action<string>? onPicked = null, Action? onSkipped = null, bool corrupted = false)
		=> ItemOffer.Open(pawn, items, onPicked, onSkipped, corrupted, AssemblyLoadContext.GetLoadContext(Assembly.GetCallingAssembly()));
}
