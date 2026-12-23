using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using DeadworksManaged.Api;
using DeadworksManaged.Game;
using Xunit;

namespace DeadworksManaged.Tests;

/// <summary>
/// A stand-in for the game's schema system and entity list, so the generated classes can be
/// exercised against plain memory. Field offsets are whatever a test declares; an
/// undeclared field is reported missing, as the native core reports one the game lacks.
/// A field's lookup is cached for the life of the process, as it is on a server, so tests
/// that need a field to behave differently each use a field of their own.
/// </summary>
internal sealed unsafe class FakeGame : IDisposable {
	private static FakeGame? _current;

	private readonly Dictionary<(string Class, string Field), (int Offset, bool Networked)> _fields = new();
	private readonly Dictionary<string, short> _chains = new();
	private readonly Dictionary<string, int> _sizes = new();
	private readonly Dictionary<string, int> _alignments = new();
	private readonly Dictionary<uint, nint> _entities = new();
	private readonly Dictionary<nint, (nint ClassName, nint DesignerName)> _names = new();
	private readonly Dictionary<string, nint> _strings = new();
	private readonly HashSet<(string Class, string Base)> _bases = new();
	private readonly List<nint> _allocations = [];

	/// <summary>Every state-change notification, as (object, field offset, chain offset).</summary>
	public List<(nint Object, int Offset, short Chain)> Notifications { get; } = [];

	public FakeGame() {
		_current = this;
		var callbacks = default(NativeCallbacks);
		callbacks.GetSchemaField = (nint)(delegate* unmanaged[Cdecl]<byte*, byte*, SchemaFieldResult*, void>)&GetSchemaField;
		callbacks.NotifyStateChanged = (nint)(delegate* unmanaged[Cdecl]<void*, int, short, int, void>)&NotifyStateChanged;
		callbacks.GetEntityFromHandle = (nint)(delegate* unmanaged[Cdecl]<uint, void*>)&GetEntityFromHandle;
		callbacks.GetEntityHandle = (nint)(delegate* unmanaged[Cdecl]<void*, uint>)&GetEntityHandle;
		callbacks.GetEntityClassname = (nint)(delegate* unmanaged[Cdecl]<void*, byte*>)&GetEntityClassname;
		callbacks.GetEntityDesignerName = (nint)(delegate* unmanaged[Cdecl]<void*, byte*>)&GetEntityDesignerName;
		callbacks.EntityDerivesFrom = (nint)(delegate* unmanaged[Cdecl]<void*, byte*, byte>)&EntityDerivesFrom;
		callbacks.GetUtlVectorSize = (nint)(delegate* unmanaged[Cdecl]<void*, int>)&GetUtlVectorSize;
		callbacks.GetUtlVectorData = (nint)(delegate* unmanaged[Cdecl]<void*, void*>)&GetUtlVectorData;
		callbacks.GetSchemaClassSize = (nint)(delegate* unmanaged[Cdecl]<byte*, int>)&GetSchemaClassSize;
		callbacks.GetSchemaClassAlignment = (nint)(delegate* unmanaged[Cdecl]<byte*, int>)&GetSchemaClassAlignment;
		callbacks.GrowUtlVector = (nint)(delegate* unmanaged[Cdecl]<void*, int, int, byte>)&GrowUtlVector;
		NativeInterop.Bind(&callbacks);
	}

	public void Dispose() {
		var none = default(NativeCallbacks);
		NativeInterop.Bind(&none);
		foreach (var allocation in _allocations) NativeMemory.Free((void*)allocation);
		_current = null;
	}

	public FakeGame Field(string className, string field, int offset, bool networked = false) {
		_fields[(className, field)] = (offset, networked);
		return this;
	}

	public FakeGame Chain(string className, short offset) { _chains[className] = offset; return this; }

	/// <summary>Declares that <paramref name="className"/> derives from <paramref name="baseClassName"/>.</summary>
	public FakeGame Derives(string className, string baseClassName) { _bases.Add((className, baseClassName)); return this; }

	public FakeGame Size(string className, int size, int alignment = 8) {
		_sizes[className] = size;
		_alignments[className] = alignment;
		return this;
	}

	public nint Allocate(int bytes) {
		nint memory = (nint)NativeMemory.AllocZeroed((nuint)bytes);
		_allocations.Add(memory);
		return memory;
	}

	private nint Text(string text) {
		if (_strings.TryGetValue(text, out var existing)) return existing;
		nint memory = Marshal.StringToCoTaskMemUTF8(text);
		return _strings[text] = memory;
	}

	/// <summary>Adds an entity of <paramref name="className"/> and returns its packed handle.</summary>
	public uint Entity(string className, string designerName, out nint memory, int bytes = 4096) {
		memory = Allocate(bytes);
		uint handle = (uint)(_entities.Count + 1) | 0x10000;
		_entities[handle] = memory;
		_names[memory] = (Text(className), Text(designerName));
		return handle;
	}

	public void Kill(uint handle) => _entities.Remove(handle);

	private static string Read(byte* text) => Marshal.PtrToStringUTF8((nint)text) ?? "";

	[UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
	private static void GetSchemaField(byte* className, byte* fieldName, SchemaFieldResult* result) {
		string cls = Read(className);
		bool found = _current!._fields.TryGetValue((cls, Read(fieldName)), out var field);
		result->Offset = field.Offset;
		result->ChainOffset = _current._chains.GetValueOrDefault(cls);
		result->Networked = (byte)(field.Networked ? 1 : 0);
		result->Found = found ? SchemaFieldResult.Present : SchemaFieldResult.Missing;
	}

	[UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
	private static void NotifyStateChanged(void* entity, int offset, short chain, int networkStateChangedOffset)
		=> _current!.Notifications.Add(((nint)entity, offset, chain));

	[UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
	private static void* GetEntityFromHandle(uint handle) => (void*)_current!._entities.GetValueOrDefault(handle);

	[UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
	private static uint GetEntityHandle(void* entity) {
		foreach (var (handle, memory) in _current!._entities)
			if (memory == (nint)entity) return handle;
		return CBaseEntity.InvalidEntityHandle;
	}

	[UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
	private static byte* GetEntityClassname(void* entity) => (byte*)_current!._names[(nint)entity].ClassName;

	[UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
	private static byte* GetEntityDesignerName(void* entity) => (byte*)_current!._names[(nint)entity].DesignerName;

	// The fake has no class hierarchy: a class "derives" from a name it starts with, or from a base a test declares.
	[UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
	private static byte EntityDerivesFrom(void* entity, byte* baseClassName) {
		string cls = Read((byte*)_current!._names[(nint)entity].ClassName), baseName = Read(baseClassName);
		return (byte)(cls.StartsWith(baseName) || _current._bases.Contains((cls, baseName)) ? 1 : 0);
	}

	[UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
	private static int GetUtlVectorSize(void* vector) => *(int*)vector;

	[UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
	private static void* GetUtlVectorData(void* vector) => *(void**)((byte*)vector + 8);

	/// <summary>How many times a vector's memory was reallocated.</summary>
	public int Growths { get; private set; }

	// As the native core does it: size, memory at +8, allocation count at +16, and a grow size at +20 that is 0 when the vector owns its memory.
	[UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
	private static byte GrowUtlVector(void* vector, int elementSize, int count) {
		int* allocated = (int*)((byte*)vector + 16);
		if (allocated[1] != 0) return 0;
		if (count <= *allocated) return 1;
		int capacity = Math.Max(count, Math.Max(*allocated * 2, 4));
		void** memory = (void**)((byte*)vector + 8);
		void* grown = NativeMemory.AllocZeroed((nuint)(capacity * elementSize));
		if (*memory != null) Buffer.MemoryCopy(*memory, grown, capacity * elementSize, *allocated * elementSize);
		_current!._allocations.Add((nint)grown);
		*memory = grown;
		*allocated = capacity;
		_current.Growths++;
		return 1;
	}

	[UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
	private static int GetSchemaClassSize(byte* className) => _current!._sizes.GetValueOrDefault(Read(className));

	[UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
	private static int GetSchemaClassAlignment(byte* className) => _current!._alignments.GetValueOrDefault(Read(className));

	/// <summary>
	/// Lays out a <c>CUtlDict</c> or <c>CUtlOrderedMap</c> at <paramref name="map"/> as the game does: a node
	/// array of four links, the key and the value, with node 1 freed (a free node's left link is itself).
	/// Returns the address of each live node's value.
	/// </summary>
	public nint[] Tree(nint map, int count, int keyOffset, int valueOffset, int stride, Action<nint, int> writeKey) {
		nint nodes = Allocate((count + 1) * stride);
		var values = new List<nint>();
		for (int i = 0, live = 0; i < count + 1; i++) {
			nint node = nodes + i * stride;
			if (i == 1) { *(int*)node = 1; continue; }
			*(int*)node = -1;
			writeKey(node + keyOffset, live++);
			values.Add(node + valueOffset);
		}
		*(int*)(map + 8) = count + 1;    // nodes handed out
		*(nint*)(map + 16) = nodes;
		*(int*)(map + 28) = count;       // elements
		return [.. values];
	}

	public nint Text(string text, bool keep) => Text(text);
}

public unsafe class GameSchemaTests {
	[Fact]
	public void Value_fields_read_and_write_at_the_offset_the_game_reports() {
		using var game = new FakeGame().Field("CBaseEntity", "m_iHealth", 0x354).Field("CBaseEntity", "m_vecAbsVelocity", 0x400);
		uint handle = game.Entity("CBaseEntity", "info_target", out nint memory);
		var entity = SchemaRegistry.Resolve<Schema.CBaseEntity>(handle)!;

		*(int*)(memory + 0x354) = 750;
		Assert.Equal(750, entity.m_iHealth);

		entity.m_iHealth = 125;
		entity.m_vecAbsVelocity = new Vector3(1, 2, 3);
		Assert.Equal(125, *(int*)(memory + 0x354));
		Assert.Equal(new Vector3(1, 2, 3), *(Vector3*)(memory + 0x400));
		Assert.Empty(game.Notifications);
	}

	[Fact]
	public void Writing_a_networked_entity_field_notifies_the_entity() {
		using var game = new FakeGame().Field("CBaseEntity", "m_iMaxHealth", 0x358, networked: true);
		uint handle = game.Entity("CBaseEntity", "info_target", out nint memory);

		SchemaRegistry.Resolve<Schema.CBaseEntity>(handle)!.m_iMaxHealth = 1;

		Assert.Equal([(memory, 0x358, (short)0)], game.Notifications);
	}

	[Fact]
	public void A_struct_inside_an_entity_notifies_the_entity_at_its_offset_there() {
		using var game = new FakeGame()
			.Field("CBaseEntity", "m_pCollision", 0x300)
			.Field("CCitadelPlayerPawn", "m_CCitadelAbilityComponent", 0x1000)
			.Field("CCitadelAbilityComponent", "m_flTimeScale", 0x40, networked: true);
		uint handle = game.Entity("CCitadelPlayerPawn", "player", out nint memory, bytes: 0x2000);
		var pawn = SchemaRegistry.Resolve<Schema.CCitadelPlayerPawn>(handle)!;

		pawn.m_CCitadelAbilityComponent.m_flTimeScale = 3f;

		Assert.Equal(3f, *(float*)(memory + 0x1040));
		Assert.Equal([(memory, 0x1040, (short)0)], game.Notifications);
	}

	[Fact]
	public void A_struct_with_its_own_network_chain_notifies_through_it() {
		using var game = new FakeGame()
			.Field("CCitadelPlayerPawn", "m_CCitadelAbilityComponent", 0x1000)
			.Field("CCitadelAbilityComponent", "m_flParticleTimeScale", 0x44, networked: true)
			.Chain("CCitadelAbilityComponent", 0x18);
		uint handle = game.Entity("CCitadelPlayerPawn", "player", out nint memory, bytes: 0x2000);

		SchemaRegistry.Resolve<Schema.CCitadelPlayerPawn>(handle)!.m_CCitadelAbilityComponent.m_flParticleTimeScale = 3f;

		Assert.Equal([(memory + 0x1000, 0x44, (short)0x18)], game.Notifications);
	}

	[Fact]
	public void A_field_the_game_lacks_throws_with_its_name() {
		using var game = new FakeGame();
		uint handle = game.Entity("CBaseEntity", "info_target", out _);
		var entity = SchemaRegistry.Resolve<Schema.CBaseEntity>(handle)!;

		var error = Assert.Throws<SchemaFieldMissingException>(() => entity.m_iTeamNum);

		Assert.Equal("CBaseEntity", error.ClassName);
		Assert.Equal("m_iTeamNum", error.FieldName);
	}

	[Fact]
	public void A_view_of_a_removed_entity_throws_instead_of_reading_freed_memory() {
		using var game = new FakeGame().Field("CBaseEntity", "m_iHealth", 0x354).Field("CBaseEntity", "m_pCollision", 0x300);
		uint handle = game.Entity("CBaseEntity", "info_target", out _);
		var entity = SchemaRegistry.Resolve<Schema.CBaseEntity>(handle)!;
		Assert.True(entity.IsValid);

		game.Kill(handle);

		Assert.False(entity.IsValid);
		Assert.Throws<InvalidOperationException>(() => entity.m_iHealth);
	}

	[Fact]
	public void An_entity_resolves_to_its_most_derived_generated_class() {
		using var game = new FakeGame();
		uint trooper = game.Entity("CNPC_Trooper", "npc_trooper", out _);

		var entity = SchemaRegistry.Resolve(trooper);

		Assert.IsType<Schema.CNPC_Trooper>(entity);
		Assert.True(entity is Schema.CAI_BaseNPC);
		Assert.NotNull(SchemaRegistry.Resolve<Schema.CBaseEntity>(trooper));
		Assert.Null(SchemaRegistry.Resolve<Schema.CCitadelPlayerPawn>(trooper));
	}

	[Fact]
	public void An_entity_the_server_does_not_network_resolves_by_its_designer_name() {
		using var game = new FakeGame();
		uint relay = game.Entity("", "logic_relay", out _);

		Assert.IsType<Schema.CLogicRelay>(SchemaRegistry.Resolve(relay));
	}

	[Fact]
	public void A_class_newer_than_the_assembly_is_asked_of_the_game() {
		using var game = new FakeGame();
		uint handle = game.Entity("CBaseEntity_AddedNextPatch", "something_new", out _);

		Assert.IsType<Schema.CBaseEntity>(SchemaRegistry.Resolve(handle));
		Assert.NotNull(SchemaRegistry.Resolve<Schema.CBaseEntity>(handle));
		Assert.Null(SchemaRegistry.Resolve<Schema.CNPC_Trooper>(handle));
	}

	[Fact]
	public void Handles_resolve_to_entities_and_take_them_back() {
		using var game = new FakeGame().Field("CBaseEntity", "m_hOwnerEntity", 0x500);
		uint owner = game.Entity("CNPC_Trooper", "npc_trooper", out _);
		uint child = game.Entity("CBaseEntity", "info_target", out nint memory);
		var entity = SchemaRegistry.Resolve<Schema.CBaseEntity>(child)!;

		*(uint*)(memory + 0x500) = CBaseEntity.InvalidEntityHandle;
		Assert.Null(entity.m_hOwnerEntity);

		entity.m_hOwnerEntity = SchemaRegistry.Resolve<Schema.CBaseEntity>(owner);
		Assert.Equal(owner, *(uint*)(memory + 0x500));
		Assert.IsType<Schema.CNPC_Trooper>(entity.m_hOwnerEntity);

		entity.m_hOwnerEntity = null;
		Assert.Equal(CBaseEntity.InvalidEntityHandle, *(uint*)(memory + 0x500));
	}

	[Fact]
	public void Strings_read_through_the_pointer_and_fixed_arrays_in_place() {
		using var game = new FakeGame()
			.Field("CEntityInstance", "m_iszPrivateVScripts", 0x100)
			.Field("CCitadelPlayerPawn", "m_arrGoldSources", 0x800, networked: true);
		uint handle = game.Entity("CCitadelPlayerPawn", "player", out nint memory);
		var pawn = SchemaRegistry.Resolve<Schema.CCitadelPlayerPawn>(handle)!;

		Assert.Equal("", pawn.m_iszPrivateVScripts);
		pawn.m_iszPrivateVScripts = "scripts/thing.lua";
		Assert.Equal("scripts/thing.lua", pawn.m_iszPrivateVScripts);

		var gold = pawn.m_arrGoldSources;
		gold[2] = 77;
		Assert.Equal(77, *(int*)(memory + 0x800 + 2 * sizeof(int)));
		Assert.Equal(77, gold[2]);
		Assert.Equal((memory, 0x800 + 2 * sizeof(int), (short)0), game.Notifications[^1]);
		Assert.Throws<ArgumentOutOfRangeException>(() => gold[gold.Count]);
	}

	[Fact]
	public void A_vector_of_values_grows_shrinks_and_tells_the_game() {
		using var game = new FakeGame().Field("CCitadelPlayerPawn", "m_vecQuickbuyQueue", 0x900, networked: true);
		uint handle = game.Entity("CCitadelPlayerPawn", "player", out nint memory);
		var queue = SchemaRegistry.Resolve<Schema.CCitadelPlayerPawn>(handle)!.m_vecQuickbuyQueue;

		Assert.Empty(queue);
		for (uint i = 1; i <= 5; i++) queue.Add(i * 10);
		queue.Insert(1, 15);
		Assert.Equal([10u, 15u, 20u, 30u, 40u, 50u], queue.ToArray());
		Assert.Equal(6, *(int*)(memory + 0x900));
		Assert.Equal(8, *(int*)(memory + 0x900 + 16));      // 4, then doubled once
		Assert.Equal(2, game.Growths);
		Assert.Equal((memory, 0x900, (short)0), game.Notifications[^1]);

		queue.RemoveAt(0);
		Assert.Equal([15u, 20u, 30u, 40u, 50u], queue.ToArray());
		Assert.Throws<ArgumentOutOfRangeException>(() => queue.RemoveAt(5));
		queue.Clear();
		Assert.Empty(queue);
		Assert.Equal(8, *(int*)(memory + 0x900 + 16));      // the memory stays
	}

	[Fact]
	public void A_fixed_array_and_a_vector_that_does_not_own_its_memory_refuse_to_grow() {
		using var game = new FakeGame()
			.Field("CCitadelPlayerPawn", "m_arrGoldSources", 0x800)
			.Field("CCitadelPlayerPawn", "m_vecQuickbuyQueue", 0x900);
		uint handle = game.Entity("CCitadelPlayerPawn", "player", out nint memory);
		var pawn = SchemaRegistry.Resolve<Schema.CCitadelPlayerPawn>(handle)!;

		Assert.Throws<NotSupportedException>(() => pawn.m_arrGoldSources.Add(1));
		*(int*)(memory + 0x900 + 20) = 1;   // a grow size: the memory is not the vector's to reallocate
		Assert.Throws<NotSupportedException>(() => pawn.m_vecQuickbuyQueue.Add(1));
		Assert.Equal(0, *(int*)(memory + 0x900));
	}

	[Fact]
	public void A_game_time_reads_as_seconds_and_the_new_value_types_have_the_games_sizes() {
		Assert.Equal(4, sizeof(GameTime));
		Assert.Equal(32, sizeof(Transform));
		Assert.Equal(48, sizeof(Matrix3x4));
		Assert.Equal(8, sizeof(ResourceHandle));

		GameTime time = 12.5f;
		float seconds = time;
		Assert.Equal(12.5f, seconds);
		Assert.True(new GameTime(3f) < new GameTime(4f) ? true : false);

		var transform = new Transform(new Vector3(1, 2, 3), Quaternion.Identity);
		Assert.Equal(1f, ((float*)&transform)[3]);         // the game keeps 1 in the position's fourth float
		Assert.Equal(1f, ((float*)&transform)[7]);

		var matrix = new Matrix3x4 { M11 = 1, M22 = 1, M33 = 1, Translation = new Vector3(4, 5, 6) };
		Assert.Equal(new Vector3(4, 5, 6), Vector3.Transform(Vector3.Zero, matrix.ToMatrix4x4()));
	}

	[Fact]
	public void Buffer_strings_read_from_the_field_or_from_the_heap() {
		using var game = new FakeGame()
			.Field("CitadelAbilityVData", "m_skillshotMissParticle", 0x100)
			.Field("CitadelAbilityVData", "m_strAbilityImage", 0x200)
			.Field("CitadelAbilityVData", "m_strCastSound", 0x300);
		nint memory = game.Allocate(0x400);
		var vdata = SchemaObject.At<Schema.CitadelAbilityVData>(memory);

		// In the field: length, then a size with the stack-allocated bit, then the text.
		*(uint*)(memory + 0x100) = 5;
		*(uint*)(memory + 0x104) = 0xC00000C8;
		"hello"u8.CopyTo(new Span<byte>((void*)(memory + 0x108), 5));
		Assert.Equal("hello", vdata.m_skillshotMissParticle);

		// On the heap: the size has no stack bit and a pointer follows.
		nint heap = game.Allocate(32);
		"file://{images}/a.psd"u8.CopyTo(new Span<byte>((void*)heap, 21));
		*(uint*)(memory + 0x200) = 21 | 0x80000000;
		*(uint*)(memory + 0x204) = 0x80000020;
		*(nint*)(memory + 0x208) = heap;
		Assert.Equal("file://{images}/a.psd", vdata.m_strAbilityImage);

		// Empty: no length, whatever the rest says.
		*(uint*)(memory + 0x304) = 0xC0000008;
		Assert.Equal("", vdata.m_strCastSound);
	}

	[Fact]
	public void A_dictionary_of_structs_is_read_by_name_and_skips_free_nodes() {
		using var game = new FakeGame()
			.Field("CitadelAbilityVData", "m_mapAbilityProperties", 0x40)
			.Field("CitadelAbilityProperty_t", "m_strValue", 0x10)
			.Size("CitadelAbilityProperty_t", 240);
		nint data = game.Allocate(0x100);
		string[] names = ["AbilityCooldown", "Damage"];
		// Four 32-bit links, an 8-byte key, then the value: a node is 16 + 8 + 240 bytes.
		nint[] values = game.Tree(data + 0x40, names.Length, keyOffset: 16, valueOffset: 24, stride: 264,
			(key, i) => *(nint*)key = game.Text(names[i], keep: true));
		*(nint*)(values[0] + 0x10) = game.Text("18", keep: true);
		*(nint*)(values[1] + 0x10) = game.Text("120", keep: true);

		var properties = SchemaObject.At<Schema.CitadelAbilityVData>(data).m_mapAbilityProperties;

		Assert.Equal(2, properties.Count);
		Assert.Equal(["AbilityCooldown", "Damage"], properties.Keys);
		Assert.Equal("120", properties["damage"]!.m_strValue);   // keys compare as the game's do
		Assert.Null(properties["Range"]);
	}

	[Fact]
	public void A_map_from_an_enum_packs_a_small_value_right_after_the_key() {
		using var game = new FakeGame().Field("CitadelHeroData_t", "m_mapStartingStats", 0x80);
		nint data = game.Allocate(0x100);
		// A 4-byte key and a 4-byte value fit after the links with no padding: a node is 24 bytes.
		nint[] values = game.Tree(data + 0x80, 2, keyOffset: 16, valueOffset: 20, stride: 24,
			(key, i) => *(uint*)key = (uint)(i == 0 ? Schema.EStatsType.EMaxHealth : Schema.EStatsType.EStamina));
		*(float*)values[0] = 680f;
		*(float*)values[1] = 3f;

		var stats = SchemaObject.At<Schema.CitadelHeroData_t>(data).m_mapStartingStats;

		Assert.Equal(680f, stats[Schema.EStatsType.EMaxHealth]);
		Assert.Equal(3f, stats[Schema.EStatsType.EStamina]);
		Assert.Null(stats[Schema.EStatsType.EBaseHealthRegen]);
	}

	[Fact]
	public void An_embedded_subclass_is_the_data_its_second_pointer_names() {
		using var game = new FakeGame().Field("CitadelAbilityVData", "m_AutoChannelModifier", 0x20);
		nint data = game.Allocate(0x100), modifier = game.Allocate(0x40);
		var ability = SchemaObject.At<Schema.CitadelAbilityVData>(data);

		*(nint*)(data + 0x20) = 0x1234;    // the vtable of the embedded subclass itself
		Assert.Null(ability.m_AutoChannelModifier);

		*(nint*)(data + 0x28) = modifier;
		*(nint*)(modifier + 0x10) = game.Text("ability_x/modifier_y", keep: true);
		Assert.Equal(modifier, ability.m_AutoChannelModifier!.Handle);
		Assert.Equal("ability_x/modifier_y", ability.m_AutoChannelModifier!.EntryName);
	}

	[Fact]
	public void Vectors_of_values_walk_the_games_buffer() {
		using var game = new FakeGame().Field("CBaseEntity", "m_aThinkFunctions", 0x200);
		uint handle = game.Entity("CBaseEntity", "info_target", out nint memory);
		nint data = game.Allocate(4 * sizeof(int));
		for (int i = 0; i < 4; i++) *(int*)(data + i * sizeof(int)) = i * 10;
		*(int*)(memory + 0x200) = 4;
		*(nint*)(memory + 0x208) = data;

		var list = new SchemaValueList<int>(SchemaRegistry.Resolve<Schema.CBaseEntity>(handle)!, new SchemaField("CBaseEntity", "m_aThinkFunctions"), -1);

		Assert.Equal(4, list.Count);
		Assert.Equal([0, 10, 20, 30], list.ToArray());
		Assert.Throws<ArgumentOutOfRangeException>(() => list[4]);
	}

	[Fact]
	public void Equality_is_by_native_object() {
		using var game = new FakeGame();
		uint handle = game.Entity("CNPC_Trooper", "npc_trooper", out _);
		var first = SchemaRegistry.Resolve(handle);
		var again = SchemaRegistry.Resolve<Schema.CBaseEntity>(handle);
		var other = SchemaRegistry.Resolve(game.Entity("CNPC_Trooper", "npc_trooper", out _));

		Assert.Equal<SchemaObject>(first, again);
		Assert.NotEqual<SchemaObject>(first, other);
		Assert.True(first == again);   // two views, one entity
		Assert.True(first != other);
		Assert.False(first == null);
	}

	[Fact]
	public void A_curated_wrapper_and_its_schema_view_lead_to_each_other() {
		using var game = new FakeGame();
		uint handle = game.Entity("CCitadelPlayerPawn", "player", out _);
		var view = SchemaRegistry.Resolve<Schema.CCitadelPlayerPawn>(handle)!;

		CCitadelPlayerPawn wrapper = view.Entity!;   // typed: no As<>() to get the curated pawn back
		Assert.Equal(handle, wrapper.EntityHandle);
		Assert.IsType<Schema.CCitadelPlayerPawn>(wrapper.Schema);
		Assert.True(wrapper.Schema == view);
		Assert.IsType<Schema.CCitadelPlayerPawn>(((CBaseEntity)wrapper).Schema); // the most derived class, whatever the wrapper's type
		Assert.Equal("CCitadelPlayerPawn #" + view.EntityIndex + " (player)", view.ToString());

		game.Kill(handle);
		Assert.Null(view.Entity);
		Assert.EndsWith("[gone]", view.ToString());
	}

	[Fact]
	public void Cast_and_AsSchema_view_the_same_object_as_another_class() {
		using var game = new FakeGame()
			.Field("CBaseEntity", "m_nSubclassID", 0x600)
			.Field("CitadelAbilityVData", "m_strCastDelaySound", 0x10);
		uint handle = game.Entity("CCitadelBaseAbility", "citadel_ability_x", out nint memory);
		nint data = game.Allocate(0x100);
		*(nint*)(memory + 0x604) = data;   // the data pointer sits right after the subclass id
		*(uint*)(data + 0x10) = 3;
		*(uint*)(data + 0x14) = 0xC0000008;
		"abc"u8.CopyTo(new Span<byte>((void*)(data + 0x18), 3));
		var ability = SchemaRegistry.Resolve<Schema.CCitadelBaseAbility>(handle)!;

		var vdata = ability.SubclassVData<Schema.CitadelAbilityVData>()!;
		Assert.Equal(data, vdata.Handle);
		Assert.Equal("abc", vdata.m_strCastDelaySound);
		Assert.Equal(data, ability.Entity!.SubclassVData!.AsSchema<Schema.CitadelAbilityVData>().Handle);

		// Cast keeps following the entity, so it is as safe as the view it came from.
		var asBase = ability.Cast<Schema.CBaseEntity>();
		Assert.Equal(memory, asBase.Handle);
		game.Kill(handle);
		Assert.False(asBase.IsValid);
	}

	[Fact]
	public void Spawn_keys_keep_their_typed_values() {
		var keys = new Keys.CDynamicProp { origin = new Vector3(1, 2, 3), rendercolor = new Color32(255, 0, 0), model = "models/a.vmdl" };

		Assert.Equal(new Vector3(1, 2, 3), keys.origin);
		Assert.Equal(new Color32(255, 0, 0), keys.rendercolor);
		Assert.Equal("models/a.vmdl", keys.model);

		keys.model = null;
		Assert.Null(keys.model);
	}

	[Fact]
	public void Generated_names_are_the_games_names() {
		Assert.Equal("prop_dynamic", EntityNames.prop_dynamic);
		Assert.Equal("Kill", Inputs.CBaseEntity.Kill);
		Assert.Equal("Kill", Inputs.CBaseModelEntity.Kill);
		Assert.Equal("sv_cheats", ConVars.sv_cheats.Name);
		Assert.Equal("changelevel", nameof(ConCommands.changelevel));
		Assert.NotNull(typeof(Schema.TakeDamageFlags_t).GetCustomAttributes(typeof(FlagsAttribute), false).SingleOrDefault());
		Assert.Equal("hero_inferno", HeroNames.hero_inferno);
		Assert.True(GameBuild.Version > 6000);
	}
}
