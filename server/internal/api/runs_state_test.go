package api

import (
	"testing"

	rediscache "fg-api/internal/cache/redis"
	"fg-api/internal/sim"
)

func TestRunStateRoundTripPreservesInvincibility(t *testing.T) {
	want := sim.State{
		Tick: 300, PosX: 1.25, PosZ: 120, Speed: 25, Score: 12,
		Bananas: 10, Diamonds: 1, Immunities: 1, ImmunityUntilTick: 480,
		Alive: true,
	}

	cached := applySimState(rediscache.RunState{}, want)
	got := runStateToSim(cached)
	if got != want {
		t.Fatalf("run state round trip = %+v, want %+v", got, want)
	}
}
