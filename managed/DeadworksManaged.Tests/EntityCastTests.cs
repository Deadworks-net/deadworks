using DeadworksManaged.Api;
using Xunit;

namespace DeadworksManaged.Tests;

// A class's match against a wrapper is cached for the life of the process, so each test uses class names of its own.
public class EntityCastTests {
	[Fact]
	public void A_concrete_ability_casts_to_the_base_ability_wrapper() {
		using var game = new FakeGame().Derives("CCitadel_Ability_CastTestDagger", "CCitadelBaseAbility");
		game.Entity("CCitadel_Ability_CastTestDagger", "ability_cast_test_dagger", out nint memory);
		var entity = new CBaseEntity(memory);

		Assert.True(entity.Is<CCitadelBaseAbility>());
		var ability = entity.As<CCitadelBaseAbility>();
		Assert.NotNull(ability);
		Assert.Equal(memory, ability.Handle);
	}

	[Fact]
	public void A_base_wrapper_matches_a_derived_class_without_its_wrapper_being_used_first() {
		using var game = new FakeGame().Derives("CCastTestPawn", "CBasePlayerPawn");
		game.Entity("CCastTestPawn", "cast_test_pawn", out nint memory);

		Assert.NotNull(new CBaseEntity(memory).As<CBasePlayerPawn>());
	}

	[Fact]
	public void An_exact_native_class_still_matches() {
		using var game = new FakeGame();
		game.Entity("CPointWorldText", "point_worldtext", out nint memory);

		Assert.NotNull(new CBaseEntity(memory).As<CPointWorldText>());
	}

	[Fact]
	public void An_unrelated_class_does_not_cast() {
		using var game = new FakeGame();
		game.Entity("CCastTestProp", "cast_test_prop", out nint memory);
		var entity = new CBaseEntity(memory);

		Assert.Null(entity.As<CCitadelBaseAbility>());
		Assert.False(entity.Is<CBasePlayerPawn>());
	}
}
