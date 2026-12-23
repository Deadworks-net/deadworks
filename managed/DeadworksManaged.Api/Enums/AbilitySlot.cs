namespace DeadworksManaged.Api;

/// <summary>Ability slot indices matching EAbilitySlots_t from the game SDK.</summary>
public enum EAbilitySlot : ushort
{
	Invalid = 0xFFFF,

	Signature1 = 0x0,
	Signature2 = 0x1,
	Signature3 = 0x2,
	Signature4 = 0x3,

	ActiveItem1 = 0x4,
	ActiveItem2 = 0x5,
	ActiveItem3 = 0x6,
	ActiveItem4 = 0x7,

	Ability_Held = 0x9,
	Ability_ZipLine = 0xa,
	Ability_Mantle = 0xB,
	Ability_ClimbRope = 0xC,
	Ability_Jump = 0xD,
	Ability_Slide = 0xE,
	Ability_Teleport = 0xF,
	Ability_ZipLineBoost = 0x10,

	Cosmetic1 = 0x11,

	Innate1 = 0x12,
	Innate2 = 0x13,
	Innate3 = 0x14,

	WeaponSecondary = 0x15,
	WeaponPrimary = 0x16,
	WeaponMelee = 0x17,

	None = 0x18,
}
