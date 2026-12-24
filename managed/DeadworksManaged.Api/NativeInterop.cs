namespace DeadworksManaged.Api;

internal static unsafe class NativeInterop
{
	private static NativeCallbacks _cb;

	public static void Bind(NativeCallbacks* source) => _cb = *source;

	public static delegate* unmanaged[Cdecl]<int, void*> GetPlayerController => (delegate* unmanaged[Cdecl]<int, void*>)_cb.GetPlayerController;
	public static delegate* unmanaged[Cdecl]<void*, void*> GetHeroPawn => (delegate* unmanaged[Cdecl]<void*, void*>)_cb.GetHeroPawn;
	public static delegate* unmanaged[Cdecl]<void*, uint, int, uint, byte, byte, byte, void*, void*, void> ModifyCurrency => (delegate* unmanaged[Cdecl]<void*, uint, int, uint, byte, byte, byte, void*, void*, void>)_cb.ModifyCurrency;
	public static delegate* unmanaged[Cdecl]<byte*, byte*, SchemaFieldResult*, void> GetSchemaField => (delegate* unmanaged[Cdecl]<byte*, byte*, SchemaFieldResult*, void>)_cb.GetSchemaField;
	public static delegate* unmanaged[Cdecl]<void*, int, short, int, void> NotifyStateChanged => (delegate* unmanaged[Cdecl]<void*, int, short, int, void>)_cb.NotifyStateChanged;
	public static delegate* unmanaged[Cdecl]<byte*, ulong> FindConVar => (delegate* unmanaged[Cdecl]<byte*, ulong>)_cb.FindConVar;
	public static delegate* unmanaged[Cdecl]<ulong, int, void> SetConVarInt => (delegate* unmanaged[Cdecl]<ulong, int, void>)_cb.SetConVarInt;
	public static delegate* unmanaged[Cdecl]<ulong, float, void> SetConVarFloat => (delegate* unmanaged[Cdecl]<ulong, float, void>)_cb.SetConVarFloat;
	public static delegate* unmanaged[Cdecl]<byte> ClearServerKeyValues => (delegate* unmanaged[Cdecl]<byte>)_cb.ClearServerKeyValues;
	public static delegate* unmanaged[Cdecl]<byte*, byte*, byte> SetServerKeyValue => (delegate* unmanaged[Cdecl]<byte*, byte*, byte>)_cb.SetServerKeyValue;
	public static delegate* unmanaged[Cdecl]<void*, byte*> GetEntityDesignerName => (delegate* unmanaged[Cdecl]<void*, byte*>)_cb.GetEntityDesignerName;
	public static delegate* unmanaged[Cdecl]<void*, byte*> GetEntityClassname => (delegate* unmanaged[Cdecl]<void*, byte*>)_cb.GetEntityClassname;
	public static delegate* unmanaged[Cdecl]<uint, void*> GetEntityFromHandle => (delegate* unmanaged[Cdecl]<uint, void*>)_cb.GetEntityFromHandle;
	public static delegate* unmanaged[Cdecl]<byte*, void> RegisterGameEvent => (delegate* unmanaged[Cdecl]<byte*, void>)_cb.RegisterGameEvent;
	public static delegate* unmanaged[Cdecl]<void*, byte*, byte, byte> GameEventGetBool => (delegate* unmanaged[Cdecl]<void*, byte*, byte, byte>)_cb.GameEventGetBool;
	public static delegate* unmanaged[Cdecl]<void*, byte*, int, int> GameEventGetInt => (delegate* unmanaged[Cdecl]<void*, byte*, int, int>)_cb.GameEventGetInt;
	public static delegate* unmanaged[Cdecl]<void*, byte*, float, float> GameEventGetFloat => (delegate* unmanaged[Cdecl]<void*, byte*, float, float>)_cb.GameEventGetFloat;
	public static delegate* unmanaged[Cdecl]<void*, byte*, byte*, byte*> GameEventGetString => (delegate* unmanaged[Cdecl]<void*, byte*, byte*, byte*>)_cb.GameEventGetString;
	public static delegate* unmanaged[Cdecl]<void*, byte*, byte, void> GameEventSetBool => (delegate* unmanaged[Cdecl]<void*, byte*, byte, void>)_cb.GameEventSetBool;
	public static delegate* unmanaged[Cdecl]<void*, byte*, int, void> GameEventSetInt => (delegate* unmanaged[Cdecl]<void*, byte*, int, void>)_cb.GameEventSetInt;
	public static delegate* unmanaged[Cdecl]<void*, byte*, float, void> GameEventSetFloat => (delegate* unmanaged[Cdecl]<void*, byte*, float, void>)_cb.GameEventSetFloat;
	public static delegate* unmanaged[Cdecl]<void*, byte*, byte*, void> GameEventSetString => (delegate* unmanaged[Cdecl]<void*, byte*, byte*, void>)_cb.GameEventSetString;
	public static delegate* unmanaged[Cdecl]<void*, byte*, ulong, ulong> GameEventGetUint64 => (delegate* unmanaged[Cdecl]<void*, byte*, ulong, ulong>)_cb.GameEventGetUint64;
	public static delegate* unmanaged[Cdecl]<void*, byte*, void*> GameEventGetPlayerController => (delegate* unmanaged[Cdecl]<void*, byte*, void*>)_cb.GameEventGetPlayerController;
	public static delegate* unmanaged[Cdecl]<void*, byte*, void*> GameEventGetPlayerPawn => (delegate* unmanaged[Cdecl]<void*, byte*, void*>)_cb.GameEventGetPlayerPawn;
	public static delegate* unmanaged[Cdecl]<void*, byte*, uint> GameEventGetEHandle => (delegate* unmanaged[Cdecl]<void*, byte*, uint>)_cb.GameEventGetEHandle;
	/// <summary>Last parameter is NetChannelBufType_t: 0 = BUF_UNRELIABLE, 1 = BUF_RELIABLE.</summary>
	public static delegate* unmanaged[Cdecl]<int, byte*, int, ulong, int, void> SendNetMessage => (delegate* unmanaged[Cdecl]<int, byte*, int, ulong, int, void>)_cb.SendNetMessage;
	public static delegate* unmanaged[Cdecl]<int, byte*> GetNetMessageName => (delegate* unmanaged[Cdecl]<int, byte*>)_cb.GetNetMessageName;
	public static delegate* unmanaged[Cdecl]<int, byte*, void> ClientCommand => (delegate* unmanaged[Cdecl]<int, byte*, void>)_cb.ClientCommand;
	public static delegate* unmanaged[Cdecl]<void*, void> RemoveEntity => (delegate* unmanaged[Cdecl]<void*, void>)_cb.RemoveEntity;
	public static delegate* unmanaged[Cdecl]<void*, void*, byte, byte, byte, byte, void> SetPawn => (delegate* unmanaged[Cdecl]<void*, void*, byte, byte, byte, byte, void>)_cb.SetPawn;
	public static delegate* unmanaged[Cdecl]<void*, byte*, void*, void*, void*, int, byte**, float*, int, void*> AddModifier => (delegate* unmanaged[Cdecl]<void*, byte*, void*, void*, void*, int, byte**, float*, int, void*>)_cb.AddModifier;
	public static delegate* unmanaged[Cdecl]<void*, void*, byte> RemoveModifier => (delegate* unmanaged[Cdecl]<void*, void*, byte>)_cb.RemoveModifier;
	public static delegate* unmanaged[Cdecl]<void*> KV3Create => (delegate* unmanaged[Cdecl]<void*>)_cb.KV3Create;
	public static delegate* unmanaged[Cdecl]<void*, void> KV3Destroy => (delegate* unmanaged[Cdecl]<void*, void>)_cb.KV3Destroy;
	public static delegate* unmanaged[Cdecl]<void*, byte*, byte*, void> KV3SetString => (delegate* unmanaged[Cdecl]<void*, byte*, byte*, void>)_cb.KV3SetString;
	public static delegate* unmanaged[Cdecl]<void*, byte*, byte, void> KV3SetBool => (delegate* unmanaged[Cdecl]<void*, byte*, byte, void>)_cb.KV3SetBool;
	public static delegate* unmanaged[Cdecl]<void*, byte*, int, void> KV3SetInt => (delegate* unmanaged[Cdecl]<void*, byte*, int, void>)_cb.KV3SetInt;
	public static delegate* unmanaged[Cdecl]<void*, byte*, uint, void> KV3SetUInt => (delegate* unmanaged[Cdecl]<void*, byte*, uint, void>)_cb.KV3SetUInt;
	public static delegate* unmanaged[Cdecl]<void*, byte*, long, void> KV3SetInt64 => (delegate* unmanaged[Cdecl]<void*, byte*, long, void>)_cb.KV3SetInt64;
	public static delegate* unmanaged[Cdecl]<void*, byte*, ulong, void> KV3SetUInt64 => (delegate* unmanaged[Cdecl]<void*, byte*, ulong, void>)_cb.KV3SetUInt64;
	public static delegate* unmanaged[Cdecl]<void*, byte*, float, void> KV3SetFloat => (delegate* unmanaged[Cdecl]<void*, byte*, float, void>)_cb.KV3SetFloat;
	public static delegate* unmanaged[Cdecl]<void*, byte*, double, void> KV3SetDouble => (delegate* unmanaged[Cdecl]<void*, byte*, double, void>)_cb.KV3SetDouble;
	public static delegate* unmanaged[Cdecl]<void*, byte*, float, float, float, void> KV3SetVector => (delegate* unmanaged[Cdecl]<void*, byte*, float, float, float, void>)_cb.KV3SetVector;
	public static delegate* unmanaged[Cdecl]<int, void*> GetEntityByIndex => (delegate* unmanaged[Cdecl]<int, void*>)_cb.GetEntityByIndex;
	public static delegate* unmanaged[Cdecl]<void*, byte*, void*> FindEntityByName => (delegate* unmanaged[Cdecl]<void*, byte*, void*>)_cb.FindEntityByName;
	public static delegate* unmanaged[Cdecl]<void*, uint> GetEntityHandle => (delegate* unmanaged[Cdecl]<void*, uint>)_cb.GetEntityHandle;
	public static delegate* unmanaged[Cdecl]<byte*, void*> CreateEntityByName => (delegate* unmanaged[Cdecl]<byte*, void*>)_cb.CreateEntityByName;
	public static delegate* unmanaged[Cdecl]<void*, void*, void> QueueSpawnEntity => (delegate* unmanaged[Cdecl]<void*, void*, void>)_cb.QueueSpawnEntity;
	public static delegate* unmanaged[Cdecl]<void> ExecuteQueuedCreation => (delegate* unmanaged[Cdecl]<void>)_cb.ExecuteQueuedCreation;
	public static delegate* unmanaged[Cdecl]<void*, float*, float*, float*, void> Teleport => (delegate* unmanaged[Cdecl]<void*, float*, float*, float*, void>)_cb.Teleport;
	public static delegate* unmanaged[Cdecl]<void*, byte*, void*, void*, byte*, void> AcceptInput => (delegate* unmanaged[Cdecl]<void*, byte*, void*, void*, byte*, void>)_cb.AcceptInput;
	public static delegate* unmanaged[Cdecl]<void*, byte*, byte*, byte*, void> SetSchemaString => (delegate* unmanaged[Cdecl]<void*, byte*, byte*, byte*, void>)_cb.SetSchemaString;
	public static delegate* unmanaged[Cdecl]<void*> CreateEntityKeyValues => (delegate* unmanaged[Cdecl]<void*>)_cb.CreateEntityKeyValues;
	public static delegate* unmanaged[Cdecl]<void*, byte*, byte*, void> EKVSetString => (delegate* unmanaged[Cdecl]<void*, byte*, byte*, void>)_cb.EKVSetString;
	public static delegate* unmanaged[Cdecl]<void*, byte*, byte, void> EKVSetBool => (delegate* unmanaged[Cdecl]<void*, byte*, byte, void>)_cb.EKVSetBool;
	public static delegate* unmanaged[Cdecl]<void*, byte*, float, float, float, void> EKVSetVector => (delegate* unmanaged[Cdecl]<void*, byte*, float, float, float, void>)_cb.EKVSetVector;
	public static delegate* unmanaged[Cdecl]<void*, byte*, float, void> EKVSetFloat => (delegate* unmanaged[Cdecl]<void*, byte*, float, void>)_cb.EKVSetFloat;
	public static delegate* unmanaged[Cdecl]<void*, byte*, int, void> EKVSetInt => (delegate* unmanaged[Cdecl]<void*, byte*, int, void>)_cb.EKVSetInt;
	public static delegate* unmanaged[Cdecl]<void*, byte*, byte, byte, byte, byte, void> EKVSetColor => (delegate* unmanaged[Cdecl]<void*, byte*, byte, byte, byte, byte, void>)_cb.EKVSetColor;
	public static delegate* unmanaged[Cdecl]<byte*, void> PrecacheResource => (delegate* unmanaged[Cdecl]<byte*, void>)_cb.PrecacheResource;
	public static delegate* unmanaged[Cdecl]<void*, byte*, int, float, float, void> EmitSound => (delegate* unmanaged[Cdecl]<void*, byte*, int, float, float, void>)_cb.EmitSound;
	public static delegate* unmanaged[Cdecl]<byte*, byte, void*> CreateGameEvent => (delegate* unmanaged[Cdecl]<byte*, byte, void*>)_cb.CreateGameEvent;
	public static delegate* unmanaged[Cdecl]<void*, byte, byte> FireGameEvent => (delegate* unmanaged[Cdecl]<void*, byte, byte>)_cb.FireGameEvent;
	public static delegate* unmanaged[Cdecl]<void*, void> FreeGameEvent => (delegate* unmanaged[Cdecl]<void*, void>)_cb.FreeGameEvent;
	public static delegate* unmanaged[Cdecl]<void*, byte, void> ResetHero => (delegate* unmanaged[Cdecl]<void*, byte, void>)_cb.ResetHero;
	public static delegate* unmanaged[Cdecl]<byte*, void*> GetHeroData => (delegate* unmanaged[Cdecl]<byte*, void*>)_cb.GetHeroData;
	public static delegate* unmanaged[Cdecl]<void*, int, byte, void> ChangeTeam => (delegate* unmanaged[Cdecl]<void*, int, byte, void>)_cb.ChangeTeam;
	public static delegate* unmanaged[Cdecl]<void*, byte*, void> SelectHero => (delegate* unmanaged[Cdecl]<void*, byte*, void>)_cb.SelectHero;
	public static delegate* unmanaged[Cdecl]<void*, int> GetUtlVectorSize => (delegate* unmanaged[Cdecl]<void*, int>)_cb.GetUtlVectorSize;
	public static delegate* unmanaged[Cdecl]<void*, void*> GetUtlVectorData => (delegate* unmanaged[Cdecl]<void*, void*>)_cb.GetUtlVectorData;
	public static delegate* unmanaged[Cdecl]<void*, byte*, byte> RemoveAbility => (delegate* unmanaged[Cdecl]<void*, byte*, byte>)_cb.RemoveAbility;
	public static delegate* unmanaged[Cdecl]<void*, void*, byte> RemoveAbilityByEntity => (delegate* unmanaged[Cdecl]<void*, void*, byte>)_cb.RemoveAbilityByEntity;
	public static delegate* unmanaged[Cdecl]<void*, byte*, void*> FindAbilityByName => (delegate* unmanaged[Cdecl]<void*, byte*, void*>)_cb.FindAbilityByName;
	public static delegate* unmanaged[Cdecl]<void*, byte*, ushort, void*> AddAbility => (delegate* unmanaged[Cdecl]<void*, byte*, ushort, void*>)_cb.AddAbility;
	public static delegate* unmanaged[Cdecl]<void*, byte*, int, void*> AddItem => (delegate* unmanaged[Cdecl]<void*, byte*, int, void*>)_cb.AddItem;
	public static delegate* unmanaged[Cdecl]<void*, byte*, byte, byte, byte> SellItem => (delegate* unmanaged[Cdecl]<void*, byte*, byte, byte, byte>)_cb.SellItem;
	public static delegate* unmanaged[Cdecl]<void*, void*, void*, float, int, void*> CreateDamageInfo => (delegate* unmanaged[Cdecl]<void*, void*, void*, float, int, void*>)_cb.CreateDamageInfo;
	public static delegate* unmanaged[Cdecl]<void*, void> DestroyDamageInfo => (delegate* unmanaged[Cdecl]<void*, void>)_cb.DestroyDamageInfo;
	public static delegate* unmanaged[Cdecl]<void*, void*, void> TakeDamage => (delegate* unmanaged[Cdecl]<void*, void*, void>)_cb.TakeDamage;
	public static delegate* unmanaged[Cdecl]<void*, void*, void> ApplyDamage => (delegate* unmanaged[Cdecl]<void*, void*, void>)_cb.ApplyDamage;
	public static delegate* unmanaged[Cdecl]<byte*, void> PrecacheHero => (delegate* unmanaged[Cdecl]<byte*, void>)_cb.PrecacheHero;
	public static delegate* unmanaged[Cdecl]<byte*, byte*, ulong, void> RegisterConCommand => (delegate* unmanaged[Cdecl]<byte*, byte*, ulong, void>)_cb.RegisterConCommand;
	public static delegate* unmanaged[Cdecl]<byte*, void> UnregisterConCommand => (delegate* unmanaged[Cdecl]<byte*, void>)_cb.UnregisterConCommand;
	public static delegate* unmanaged[Cdecl]<byte*, byte*, byte*, ulong, ulong> CreateConVar => (delegate* unmanaged[Cdecl]<byte*, byte*, byte*, ulong, ulong>)_cb.CreateConVar;
	public static delegate* unmanaged[Cdecl]<byte*, void> ExecuteServerCommand => (delegate* unmanaged[Cdecl]<byte*, void>)_cb.ExecuteServerCommand;
	public static delegate* unmanaged[Cdecl]<void*, byte*, void> SetModel => (delegate* unmanaged[Cdecl]<void*, byte*, void>)_cb.SetModel;
	public static delegate* unmanaged[Cdecl]<void*, byte*> GetModelName => (delegate* unmanaged[Cdecl]<void*, byte*>)_cb.GetModelName;
	public static nint TraceShapeFn => _cb.TraceShapeFn;
	public static void** PhysicsQueryPtr => (void**)_cb.PhysicsQueryPtr;
	public static delegate* unmanaged[Cdecl]<ushort, ConVarInfoNative*, byte> GetConVarAt => (delegate* unmanaged[Cdecl]<ushort, ConVarInfoNative*, byte>)_cb.GetConVarAt;
	public static delegate* unmanaged[Cdecl]<ushort, ConCommandInfoNative*, byte> GetConCommandAt => (delegate* unmanaged[Cdecl]<ushort, ConCommandInfoNative*, byte>)_cb.GetConCommandAt;
	public static delegate* unmanaged[Cdecl]<void*, short, byte, byte, int> ExecuteAbilityBySlot => (delegate* unmanaged[Cdecl]<void*, short, byte, byte, int>)_cb.ExecuteAbilityBySlot;
	public static delegate* unmanaged[Cdecl]<void*, int, byte, byte, int> ExecuteAbilityByID => (delegate* unmanaged[Cdecl]<void*, int, byte, byte, int>)_cb.ExecuteAbilityByID;
	public static delegate* unmanaged[Cdecl]<void*, void*, byte, byte, int> ExecuteAbility => (delegate* unmanaged[Cdecl]<void*, void*, byte, byte, int>)_cb.ExecuteAbility;
	public static delegate* unmanaged[Cdecl]<void*, short, void*> GetAbilityBySlot => (delegate* unmanaged[Cdecl]<void*, short, void*>)_cb.GetAbilityBySlot;
	public static delegate* unmanaged[Cdecl]<void*, byte, void> ToggleActivate => (delegate* unmanaged[Cdecl]<void*, byte, void>)_cb.ToggleActivate;
	public static delegate* unmanaged[Cdecl]<void*, int> GetMaxHealth => (delegate* unmanaged[Cdecl]<void*, int>)_cb.GetMaxHealth;
	public static delegate* unmanaged[Cdecl]<void*, float, int> Heal => (delegate* unmanaged[Cdecl]<void*, float, int>)_cb.Heal;
	public static delegate* unmanaged[Cdecl]<void*, float, void> SetScale => (delegate* unmanaged[Cdecl]<void*, float, void>)_cb.SetScale;
	public static delegate* unmanaged[Cdecl]<void*> GetGlobalVars => (delegate* unmanaged[Cdecl]<void*>)_cb.GetGlobalVars;
	public static delegate* unmanaged[Cdecl]<nint, void> SetEngineLogCallback => (delegate* unmanaged[Cdecl]<nint, void>)_cb.SetEngineLogCallback;
	public static delegate* unmanaged[Cdecl]<void*, int, void> SetUpgradeBits => (delegate* unmanaged[Cdecl]<void*, int, void>)_cb.SetUpgradeBits;
	public static delegate* unmanaged[Cdecl]<void*, void> ResetAbilityCooldown => (delegate* unmanaged[Cdecl]<void*, void>)_cb.ResetAbilityCooldown;
	public static delegate* unmanaged[Cdecl]<void*, int> GetAbilityMaxCharges => (delegate* unmanaged[Cdecl]<void*, int>)_cb.GetAbilityMaxCharges;
	public static delegate* unmanaged[Cdecl]<byte*, void> SetServerAddons => (delegate* unmanaged[Cdecl]<byte*, void>)_cb.SetServerAddons;
	public static delegate* unmanaged[Cdecl]<byte*, byte*, int, byte> AddFileSystemSearchPath => (delegate* unmanaged[Cdecl]<byte*, byte*, int, byte>)_cb.AddFileSystemSearchPath;
	public static delegate* unmanaged[Cdecl]<ulong, int> GetConVarInt => (delegate* unmanaged[Cdecl]<ulong, int>)_cb.GetConVarInt;
	public static delegate* unmanaged[Cdecl]<ulong, float> GetConVarFloat => (delegate* unmanaged[Cdecl]<ulong, float>)_cb.GetConVarFloat;
	public static delegate* unmanaged[Cdecl]<ulong, byte*> GetConVarString => (delegate* unmanaged[Cdecl]<ulong, byte*>)_cb.GetConVarString;
	public static delegate* unmanaged[Cdecl]<ulong, byte*, byte> SetConVarString => (delegate* unmanaged[Cdecl]<ulong, byte*, byte>)_cb.SetConVarString;
	public static delegate* unmanaged[Cdecl]<ulong, byte> GetConVarBool => (delegate* unmanaged[Cdecl]<ulong, byte>)_cb.GetConVarBool;
	public static delegate* unmanaged[Cdecl]<byte*, byte> HasCommandLineParm => (delegate* unmanaged[Cdecl]<byte*, byte>)_cb.HasCommandLineParm;
	public static delegate* unmanaged[Cdecl]<void*, byte*, byte*, void> EKVSetStringToken => (delegate* unmanaged[Cdecl]<void*, byte*, byte*, void>)_cb.EKVSetStringToken;
	public static delegate* unmanaged[Cdecl]<byte*, uint*, byte*> ResolveDesignerName => (delegate* unmanaged[Cdecl]<byte*, uint*, byte*>)_cb.ResolveDesignerName;
	public static delegate* unmanaged[Cdecl]<int, uint, void*> LookupVDataByHash => (delegate* unmanaged[Cdecl]<int, uint, void*>)_cb.LookupVDataByHash;
	public static delegate* unmanaged[Cdecl]<void*, void> SpawnObserverPawn => (delegate* unmanaged[Cdecl]<void*, void>)_cb.SpawnObserverPawn;
	public static delegate* unmanaged[Cdecl]<void*, void*, byte> ObserverServicesSetTarget => (delegate* unmanaged[Cdecl]<void*, void*, byte>)_cb.ObserverServicesSetTarget;
	public static delegate* unmanaged[Cdecl]<void*, int, void> ObserverServicesSetMode => (delegate* unmanaged[Cdecl]<void*, int, void>)_cb.ObserverServicesSetMode;
	public static delegate* unmanaged[Cdecl]<uint> TakeSoundEventGuid => (delegate* unmanaged[Cdecl]<uint>)_cb.TakeSoundEventGuid;

	// Variant accessors (used by EntityIOValue)
	public static delegate* unmanaged[Cdecl]<void*, byte> VariantGetType => (delegate* unmanaged[Cdecl]<void*, byte>)_cb.VariantGetType;
	public static delegate* unmanaged[Cdecl]<void*, byte*> VariantToCString => (delegate* unmanaged[Cdecl]<void*, byte*>)_cb.VariantToCString;
	public static delegate* unmanaged[Cdecl]<void*, long> VariantToInt64 => (delegate* unmanaged[Cdecl]<void*, long>)_cb.VariantToInt64;
	public static delegate* unmanaged[Cdecl]<void*, double> VariantToFloat64 => (delegate* unmanaged[Cdecl]<void*, double>)_cb.VariantToFloat64;
	public static delegate* unmanaged[Cdecl]<void*, byte> VariantToBool => (delegate* unmanaged[Cdecl]<void*, byte>)_cb.VariantToBool;
	public static delegate* unmanaged[Cdecl]<void*, uint> VariantToEHandle => (delegate* unmanaged[Cdecl]<void*, uint>)_cb.VariantToEHandle;
	public static delegate* unmanaged[Cdecl]<void*, float*, void> VariantToVector => (delegate* unmanaged[Cdecl]<void*, float*, void>)_cb.VariantToVector;
	public static delegate* unmanaged[Cdecl]<void*, uint> VariantToColor => (delegate* unmanaged[Cdecl]<void*, uint>)_cb.VariantToColor;
	public static delegate* unmanaged[Cdecl]<byte*, ulong, byte> AddConCommandFlags => (delegate* unmanaged[Cdecl]<byte*, ulong, byte>)_cb.AddConCommandFlags;

	// Item imbuement
	public static delegate* unmanaged[Cdecl]<byte*, int> GetItemImbueEffects => (delegate* unmanaged[Cdecl]<byte*, int>)_cb.GetItemImbueEffects;
	public static delegate* unmanaged[Cdecl]<void*, byte*, byte> CanImbueAbility => (delegate* unmanaged[Cdecl]<void*, byte*, byte>)_cb.CanImbueAbility;
	public static delegate* unmanaged[Cdecl]<void*, void*, byte> ImbueAbility => (delegate* unmanaged[Cdecl]<void*, void*, byte>)_cb.ImbueAbility;

	// Game state
	public static delegate* unmanaged[Cdecl]<void*, int, void> ChangeGameState => (delegate* unmanaged[Cdecl]<void*, int, void>)_cb.ChangeGameState;
	public static delegate* unmanaged[Cdecl]<uint, uint, void> SetWaitingForPlayersRoster => (delegate* unmanaged[Cdecl]<uint, uint, void>)_cb.SetWaitingForPlayersRoster;

	// Pawn force-respawn
	public static delegate* unmanaged[Cdecl]<void*, byte, void> ForceRespawn => (delegate* unmanaged[Cdecl]<void*, byte, void>)_cb.ForceRespawn;

	// Fake clients
	public static delegate* unmanaged[Cdecl]<byte*, int> CreateFakeClient => (delegate* unmanaged[Cdecl]<byte*, int>)_cb.CreateFakeClient;
	public static delegate* unmanaged[Cdecl]<int, int, void> DisconnectClient => (delegate* unmanaged[Cdecl]<int, int, void>)_cb.DisconnectClient;
	public static delegate* unmanaged[Cdecl]<byte, void> SetMatchStartOnAnyMap => (delegate* unmanaged[Cdecl]<byte, void>)_cb.SetMatchStartOnAnyMap;
	public static delegate* unmanaged[Cdecl]<byte> GetMatchStartOnAnyMap => (delegate* unmanaged[Cdecl]<byte>)_cb.GetMatchStartOnAnyMap;
	public static delegate* unmanaged[Cdecl]<int, byte> IsClientAuthenticated => (delegate* unmanaged[Cdecl]<int, byte>)_cb.IsClientAuthenticated;
	public static delegate* unmanaged[Cdecl]<int, byte*, int, void> KickClient => (delegate* unmanaged[Cdecl]<int, byte*, int, void>)_cb.KickClient;
	public static delegate* unmanaged[Cdecl]<byte*, byte> IsMapValid => (delegate* unmanaged[Cdecl]<byte*, byte>)_cb.IsMapValid;
	public static delegate* unmanaged[Cdecl]<byte*, void> SetConnectRejectReason => (delegate* unmanaged[Cdecl]<byte*, void>)_cb.SetConnectRejectReason;
	public static delegate* unmanaged[Cdecl]<byte*, int> GetSchemaClassSize => (delegate* unmanaged[Cdecl]<byte*, int>)_cb.GetSchemaClassSize;
	public static delegate* unmanaged[Cdecl]<byte*, int> GetSchemaClassAlignment => (delegate* unmanaged[Cdecl]<byte*, int>)_cb.GetSchemaClassAlignment;
	public static delegate* unmanaged[Cdecl]<void*, int, int, byte> GrowUtlVector => (delegate* unmanaged[Cdecl]<void*, int, int, byte>)_cb.GrowUtlVector;
	public static delegate* unmanaged[Cdecl]<int, byte*, byte> ExecuteCommandAsPlayer => (delegate* unmanaged[Cdecl]<int, byte*, byte>)_cb.ExecuteCommandAsPlayer;

	// Entity movement and class checks
	public static delegate* unmanaged[Cdecl]<void*, byte, void> SetMoveType => (delegate* unmanaged[Cdecl]<void*, byte, void>)_cb.SetMoveType;
	public static delegate* unmanaged[Cdecl]<void*, float, void> SetGravityScale => (delegate* unmanaged[Cdecl]<void*, float, void>)_cb.SetGravityScale;
	public static delegate* unmanaged[Cdecl]<void*, byte*, byte> EntityDerivesFrom => (delegate* unmanaged[Cdecl]<void*, byte*, byte>)_cb.EntityDerivesFrom;

	// Collision. The byte after the collision pointer picks the mask: 0 = InteractsAs, 1 = InteractsWith, 2 = InteractsExclude.
	public static delegate* unmanaged[Cdecl]<void*, byte, ulong, void> AddCollisionLayers => (delegate* unmanaged[Cdecl]<void*, byte, ulong, void>)_cb.AddCollisionLayers;
	public static delegate* unmanaged[Cdecl]<void*, byte, ulong, void> RemoveCollisionLayers => (delegate* unmanaged[Cdecl]<void*, byte, ulong, void>)_cb.RemoveCollisionLayers;
	public static delegate* unmanaged[Cdecl]<void*, byte, void> SetCollisionGroup => (delegate* unmanaged[Cdecl]<void*, byte, void>)_cb.SetCollisionGroup;
	public static delegate* unmanaged[Cdecl]<void*, byte, void> SetSolid => (delegate* unmanaged[Cdecl]<void*, byte, void>)_cb.SetSolid;
	public static delegate* unmanaged[Cdecl]<void*, byte, void> SetSolidFlags => (delegate* unmanaged[Cdecl]<void*, byte, void>)_cb.SetSolidFlags;
	public static delegate* unmanaged[Cdecl]<void*, byte, void> SetCollisionEnabled => (delegate* unmanaged[Cdecl]<void*, byte, void>)_cb.SetCollisionEnabled;
	public static delegate* unmanaged[Cdecl]<void*, void*, byte, void> SetEntityCollisionsWith => (delegate* unmanaged[Cdecl]<void*, void*, byte, void>)_cb.SetEntityCollisionsWith;
	public static delegate* unmanaged[Cdecl]<void*, float*, byte, float, void> NpcMoveTo => (delegate* unmanaged[Cdecl]<void*, float*, byte, float, void>)_cb.NpcMoveTo;
	public static delegate* unmanaged[Cdecl]<void*, byte, void> NpcStopMoving => (delegate* unmanaged[Cdecl]<void*, byte, void>)_cb.NpcStopMoving;
	public static delegate* unmanaged[Cdecl]<void*, void*, void> NpcSetEnemy => (delegate* unmanaged[Cdecl]<void*, void*, void>)_cb.NpcSetEnemy;
	public static delegate* unmanaged[Cdecl]<void*, int, void> NpcSetState => (delegate* unmanaged[Cdecl]<void*, int, void>)_cb.NpcSetState;
	public static delegate* unmanaged[Cdecl]<void*, byte*, byte> NpcSetSchedule => (delegate* unmanaged[Cdecl]<void*, byte*, byte>)_cb.NpcSetSchedule;
	public static delegate* unmanaged[Cdecl]<void*, byte, void> NpcSetMinion => (delegate* unmanaged[Cdecl]<void*, byte, void>)_cb.NpcSetMinion;
	public static delegate* unmanaged[Cdecl]<void*, void*> NpcGetSummoner => (delegate* unmanaged[Cdecl]<void*, void*>)_cb.NpcGetSummoner;
	public static delegate* unmanaged[Cdecl]<void*, uint, void> NpcSetSummoner => (delegate* unmanaged[Cdecl]<void*, uint, void>)_cb.NpcSetSummoner;
	public static delegate* unmanaged[Cdecl]<float*, float, int, float*, byte> NavGetNearestPoint => (delegate* unmanaged[Cdecl]<float*, float, int, float*, byte>)_cb.NavGetNearestPoint;
	public static delegate* unmanaged[Cdecl]<float*, float*, int, uint, float*, int*, int, int> NavFindPath => (delegate* unmanaged[Cdecl]<float*, float*, int, uint, float*, int*, int, int>)_cb.NavFindPath;
	public static delegate* unmanaged[Cdecl]<float*, float, int, void*, byte> NavGetArea => (delegate* unmanaged[Cdecl]<float*, float, int, void*, byte>)_cb.NavGetArea;
	public static delegate* unmanaged[Cdecl]<float*, float, int, float*, byte> NavGetGroundHeight => (delegate* unmanaged[Cdecl]<float*, float, int, float*, byte>)_cb.NavGetGroundHeight;
	public static delegate* unmanaged[Cdecl]<float*, float*, int, float*, float*, byte> NavRaycast => (delegate* unmanaged[Cdecl]<float*, float*, int, float*, float*, byte>)_cb.NavRaycast;
	public static delegate* unmanaged[Cdecl]<float*, float, float, int, float*, byte> NavGetRandomPoint => (delegate* unmanaged[Cdecl]<float*, float, float, int, float*, byte>)_cb.NavGetRandomPoint;
	public static delegate* unmanaged[Cdecl]<void*, void*> BotGetBrain => (delegate* unmanaged[Cdecl]<void*, void*>)_cb.BotGetBrain;
	public static delegate* unmanaged[Cdecl]<void*, void*> BotGetPawn => (delegate* unmanaged[Cdecl]<void*, void*>)_cb.BotGetPawn;
	public static delegate* unmanaged[Cdecl]<void*, float*, void*, byte> BotGetMoveInput => (delegate* unmanaged[Cdecl]<void*, float*, void*, byte>)_cb.BotGetMoveInput;
	public static delegate* unmanaged[Cdecl]<int> BotGetMatchFlagOffset => (delegate* unmanaged[Cdecl]<int>)_cb.BotGetMatchFlagOffset;
	public static delegate* unmanaged[Cdecl]<void*, byte*, int, float*, byte, void*> BotCreate => (delegate* unmanaged[Cdecl]<void*, byte*, int, float*, byte, void*>)_cb.BotCreate;
	public static delegate* unmanaged[Cdecl]<void*, int, byte> BotSetLane => (delegate* unmanaged[Cdecl]<void*, int, byte>)_cb.BotSetLane;
	public static delegate* unmanaged[Cdecl]<void*, int> BotGetLane => (delegate* unmanaged[Cdecl]<void*, int>)_cb.BotGetLane;
	public static delegate* unmanaged[Cdecl]<void*, void*> BotGetDifficulty => (delegate* unmanaged[Cdecl]<void*, void*>)_cb.BotGetDifficulty;
	public static delegate* unmanaged[Cdecl]<float*, float*, int, int, int, byte, void*> NpcCreateTrooper => (delegate* unmanaged[Cdecl]<float*, float*, int, int, int, byte, void*>)_cb.NpcCreateTrooper;
	public static delegate* unmanaged[Cdecl]<void*, void*> AnimGraphGetInstance => (delegate* unmanaged[Cdecl]<void*, void*>)_cb.AnimGraphGetInstance;
	public static delegate* unmanaged[Cdecl]<void*, void*> AnimGraphGetDefinition => (delegate* unmanaged[Cdecl]<void*, void*>)_cb.AnimGraphGetDefinition;
	public static delegate* unmanaged[Cdecl]<void*, byte*> AnimGraphGetVariation => (delegate* unmanaged[Cdecl]<void*, byte*>)_cb.AnimGraphGetVariation;
	public static delegate* unmanaged[Cdecl]<void*, byte**, byte*, int, int> AnimGraphGetParameters => (delegate* unmanaged[Cdecl]<void*, byte**, byte*, int, int>)_cb.AnimGraphGetParameters;
	public static delegate* unmanaged[Cdecl]<void*, int, void*, byte> AnimGraphGetValue => (delegate* unmanaged[Cdecl]<void*, int, void*, byte>)_cb.AnimGraphGetValue;
	public static delegate* unmanaged[Cdecl]<void*, int, void*, byte> AnimGraphSetOverride => (delegate* unmanaged[Cdecl]<void*, int, void*, byte>)_cb.AnimGraphSetOverride;
	public static delegate* unmanaged[Cdecl]<void*, int, byte> AnimGraphClearOverride => (delegate* unmanaged[Cdecl]<void*, int, byte>)_cb.AnimGraphClearOverride;
	public static delegate* unmanaged[Cdecl]<void*, void> AnimGraphForget => (delegate* unmanaged[Cdecl]<void*, void>)_cb.AnimGraphForget;
	public static delegate* unmanaged[Cdecl]<void*, int, byte**, int, int> AnimGraphGetKnownValues => (delegate* unmanaged[Cdecl]<void*, int, byte**, int, int>)_cb.AnimGraphGetKnownValues;
	public static delegate* unmanaged[Cdecl]<void*, byte, byte> BrokerOffer => (delegate* unmanaged[Cdecl]<void*, byte, byte>)_cb.BrokerOffer;
	public static delegate* unmanaged[Cdecl]<void*, byte> BrokerSkip => (delegate* unmanaged[Cdecl]<void*, byte>)_cb.BrokerSkip;
}
