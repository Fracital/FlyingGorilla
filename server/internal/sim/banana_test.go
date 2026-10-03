package sim

import "testing"

func TestBananaCoefAtTiers(t *testing.T) {
	cases := map[float32]float32{
		0:         1,
		999:       1,
		1000:      2,
		2499:      2,
		2500:      3,
		10000:     4,
		50000:     6,
		100000:    7,
		300000:    9,
		400000:    10,
		10000000:  11,
		99999999:  11,
	}
	for z, want := range cases {
		if got := BananaCoefAt(z); got != want {
			t.Fatalf("BananaCoefAt(%v) = %v, want %v", z, got, want)
		}
	}
}

func TestSumBananaCoefsCountsEmpty(t *testing.T) {
	if got := SumBananaCoefs(nil, 100); got != 0 {
		t.Fatalf("empty picks: got %v", got)
	}
	if got := SumBananaCoefs([]float32{0, 2500, 400000}, 999999); got != 1+3+10 {
		t.Fatalf("tiers: got %v", got)
	}
}
