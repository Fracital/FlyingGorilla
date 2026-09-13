package slot

import "testing"

func TestCostAndMultiplier(t *testing.T) {
	if got := cost(0); got.Base != 5 || got.KPower != 0 {
		t.Fatalf("grade zero cost: %+v", got)
	}
	if got := cost(3); got.Base != 5 || got.KPower != 1 {
		t.Fatalf("grade three cost: %+v", got)
	}
	if got := multiplier(0); got.Base != 5 || got.KPower != 0 {
		t.Fatalf("grade zero multiplier: %+v", got)
	}
}

func TestOutcomeMatchesClientWinRules(t *testing.T) {
	if count, symbol := outcome([]int{2, 2, 2}); count != 3 || symbol != 2 {
		t.Fatalf("three-symbol win: count=%d symbol=%d", count, symbol)
	}
	if count, symbol := outcome([]int{2, 2, 1}); count != 2 || symbol != 2 {
		t.Fatalf("left pair: count=%d symbol=%d", count, symbol)
	}
	if count, symbol := outcome([]int{1, 2, 2}); count != 2 || symbol != 2 {
		t.Fatalf("right pair: count=%d symbol=%d", count, symbol)
	}
	if count, _ := outcome([]int{2, 1, 2}); count != 0 {
		t.Fatal("reach was treated as a payout")
	}
}
