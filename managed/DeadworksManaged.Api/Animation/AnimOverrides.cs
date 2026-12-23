using System.Runtime.Loader;

namespace DeadworksManaged.Api;

/// <summary>
/// Every active <see cref="AnimOverride"/>, by entity. Picks the winner for each parameter and keeps it installed in
/// the entity's current graph instance, which the game can rebuild at any time.
/// </summary>
internal static unsafe class AnimOverrides {
	private sealed class EntityState(uint handle) {
		public uint Handle { get; } = handle;
		public nint Instance;
		public readonly List<AnimOverride> Overrides = [];
		public readonly Dictionary<int, AnimOverride> Installed = [];
	}

	// Plugins can unload off the game thread, so that path only edits these and leaves the native side to OnGameFrame.
	private static readonly object _lock = new();
	private static readonly Dictionary<uint, EntityState> _states = new();
	private static readonly Dictionary<int, AnimOverride> _winners = new();
	private static readonly List<int> _stale = new();
	private static readonly List<EntityState> _frameStates = new();
	private static readonly List<AnimOverride> _computed = new();
	private static long _sequence;

	public static void Add(AnimOverride animOverride) {
		lock (_lock) {
			uint handle = animOverride.Entity.EntityHandle;
			if (!_states.TryGetValue(handle, out var state))
				_states[handle] = state = new EntityState(handle);
			animOverride.Sequence = ++_sequence;
			animOverride.IsActive = true;
			state.Overrides.Add(animOverride);
			Sync(state);
		}
	}

	public static void Remove(AnimOverride animOverride) {
		lock (_lock) {
			if (!animOverride.IsActive || !_states.TryGetValue(animOverride.Entity.EntityHandle, out var state))
				return;
			End(animOverride);
			state.Overrides.Remove(animOverride);
			Sync(state);
		}
	}

	public static void Refresh(AnimOverride animOverride) {
		lock (_lock) {
			if (animOverride.IsActive && _states.TryGetValue(animOverride.Entity.EntityHandle, out var state))
				Sync(state);
		}
	}

	public static IReadOnlyList<AnimOverride> On(CBaseEntity entity) {
		lock (_lock)
			return _states.TryGetValue(entity.EntityHandle, out var state) ? state.Overrides.ToArray() : [];
	}

	/// <summary>The override the graph reads for a parameter, or null.</summary>
	public static AnimOverride? Applied(CBaseEntity entity, string parameter) {
		lock (_lock) {
			if (!_states.TryGetValue(entity.EntityHandle, out var state))
				return null;
			foreach (var installed in state.Installed.Values)
				if (installed.IsActive && installed.Parameter == parameter)
					return installed;
			return null;
		}
	}

	private static bool Beats(AnimOverride a, AnimOverride b)
		=> a.Priority > b.Priority || (a.Priority == b.Priority && a.Sequence > b.Sequence);

	private static void End(AnimOverride animOverride) {
		animOverride.IsActive = false;
		animOverride.IsApplied = false;
	}

	/// <summary>Installs each parameter's winner in the entity's current graph and clears the rest.</summary>
	private static void Sync(EntityState state) {
		void* entity = NativeInterop.GetEntityFromHandle(state.Handle);
		nint instance = entity != null ? (nint)NativeInterop.AnimGraphGetInstance(entity) : 0;
		if (instance != state.Instance) {
			// The old instance may already be freed, so only forget it.
			if (state.Instance != 0)
				NativeInterop.AnimGraphForget((void*)state.Instance);
			state.Instance = instance;
			foreach (var installed in state.Installed.Values)
				installed.IsApplied = false;
			state.Installed.Clear();
		}

		if (entity == null) {
			foreach (var ended in state.Overrides)
				End(ended);
			state.Overrides.Clear();
		}

		if (instance != 0 && AnimGraphTable.For(instance) is { } table) {
			_winners.Clear();
			foreach (var candidate in state.Overrides) {
				int index = table.IndexOf(candidate.Parameter);
				if (index < 0 || table.Types[index] != candidate.Type)
					continue;
				if (!_winners.TryGetValue(index, out var winner) || Beats(candidate, winner))
					_winners[index] = candidate;
			}

			_stale.Clear();
			foreach (var (index, installed) in state.Installed)
				if (!_winners.TryGetValue(index, out var winner) || winner != installed)
					_stale.Add(index);
			foreach (int index in _stale) {
				state.Installed.Remove(index, out var replaced);
				replaced!.IsApplied = false;
				if (!_winners.ContainsKey(index))
					NativeInterop.AnimGraphClearOverride((void*)instance, index);
			}

			foreach (var (index, winner) in _winners) {
				winner.IsApplied = winner.Apply(instance, index);
				if (winner.IsApplied)
					state.Installed[index] = winner;
			}
		}

		if (state.Overrides.Count == 0)
			_states.Remove(state.Handle);
	}

	/// <summary>
	/// Computes the computed overrides, ends those that ran out, and reinstalls the rest in case the game rebuilt a graph.
	/// </summary>
	internal static void OnGameFrame() {
		// Computed values run plugin code, which may add or remove overrides, so they run outside the lock.
		lock (_lock) {
			if (_states.Count == 0)
				return;
			_computed.Clear();
			foreach (var state in _states.Values)
				foreach (var candidate in state.Overrides)
					if (candidate.IsComputed)
						_computed.Add(candidate);
		}
		foreach (var computed in _computed) {
			if (!computed.IsActive)
				continue;
			try {
				computed.Compute();
			} catch (Exception ex) {
				Console.WriteLine($"[AnimGraph] The computed value of {computed.Parameter} threw, so the override ended: {ex.Message}");
				computed.Remove();
			}
		}
		_computed.Clear();

		lock (_lock) {
			if (_states.Count == 0)
				return;
			int tick = GlobalVars.TickCount;
			_frameStates.Clear();
			_frameStates.AddRange(_states.Values);
			foreach (var state in _frameStates) {
				state.Overrides.RemoveAll(candidate => {
					if (candidate.ExpireTick > tick)
						return false;
					End(candidate);
					return true;
				});
				Sync(state);
			}
		}
	}

	internal static long ExpireTick(Duration? duration) {
		if (duration is not { } d)
			return long.MaxValue;
		long ticks = d.Kind == DurationKind.Ticks
			? d.Value
			: (long)Math.Ceiling(d.Value / 1000.0 / Math.Max(GlobalVars.IntervalPerTick, 0.001f));
		return GlobalVars.TickCount + Math.Max(ticks, 1);
	}

	/// <summary>Ends the overrides a plugin made, when it unloads. The next frame hands their parameters back.</summary>
	internal static void RemoveOwnedBy(AssemblyLoadContext context) {
		lock (_lock) {
			foreach (var state in _states.Values) {
				state.Overrides.RemoveAll(candidate => {
					if (candidate.Owner != context)
						return false;
					End(candidate);
					return true;
				});
			}
		}
	}

	/// <summary>Ends every override, when all plugins unload. The next frame hands their parameters back.</summary>
	internal static void RemoveAll() {
		lock (_lock) {
			foreach (var state in _states.Values) {
				foreach (var ended in state.Overrides)
					End(ended);
				state.Overrides.Clear();
			}
		}
	}

	/// <summary>A new map: every entity and graph is gone.</summary>
	internal static void Clear() {
		lock (_lock) {
			foreach (var state in _states.Values)
				foreach (var ended in state.Overrides)
					End(ended);
			_states.Clear();
			NativeInterop.AnimGraphForget(null);
			AnimGraphTable.Clear();
		}
	}
}
