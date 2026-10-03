package sim

// Banana tier thresholds from Assets/GameObject/Banana.prefab. A banana's tier
// is the last threshold at or below its Z position, mirroring Banana.Start.
type bananaTier struct {
	appearPosition float32
	value          float32
}

var bananaTiers = []bananaTier{
	{0, 1},
	{1000, 2},
	{2500, 3},
	{10000, 4},
	{20000, 5},
	{50000, 6},
	{100000, 7},
	{200000, 8},
	{300000, 9},
	{400000, 10},
	{10000000, 11},
}

// BananaCoefAt returns the gpCoef a banana at posZ pays, matching the client's
// tier lookup. Positions before the first threshold pay the base tier.
func BananaCoefAt(posZ float32) float32 {
	coef := bananaTiers[0].value
	for _, tier := range bananaTiers {
		if tier.appearPosition <= posZ {
			coef = tier.value
		}
	}
	return coef
}

// SumBananaCoefs totals the per-pickup coefficients for a segment's pickups.
// A pickup beyond the run's validated forward progress is clamped to the goal,
// so a client cannot inflate tiers by claiming pickups past the level end.
func SumBananaCoefs(picks []float32, maxZ float32) float32 {
	total := float32(0)
	for _, z := range picks {
		if z > maxZ {
			z = maxZ
		}
		total += BananaCoefAt(z)
	}
	return total
}
