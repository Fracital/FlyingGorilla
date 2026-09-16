package gorillaeye

import (
	"testing"

	"fg-api/internal/sim"
)

var (
	benchmarkEncoded []byte
	benchmarkDecoded []sim.QuantizedInput
)

func BenchmarkEncodeBinaryInputs(b *testing.B) {
	for name, inputs := range binaryInputCorpus() {
		b.Run(name, func(b *testing.B) {
			b.ReportAllocs()
			b.SetBytes(int64(len(inputs)))
			for iteration := 0; iteration < b.N; iteration++ {
				var err error
				benchmarkEncoded, err = EncodeBinaryInputs(inputs)
				if err != nil {
					b.Fatal(err)
				}
			}
		})
	}
}

func BenchmarkDecodeBinaryInputs(b *testing.B) {
	for name, inputs := range binaryInputCorpus() {
		encoded, err := EncodeBinaryInputs(inputs)
		if err != nil {
			b.Fatal(err)
		}
		b.Run(name, func(b *testing.B) {
			b.ReportAllocs()
			b.SetBytes(int64(len(inputs)))
			for iteration := 0; iteration < b.N; iteration++ {
				benchmarkDecoded, err = DecodeBinaryInputs(encoded, len(inputs))
				if err != nil {
					b.Fatal(err)
				}
			}
		})
	}
}

func BenchmarkEncodeLegacyInputs(b *testing.B) {
	for name, inputs := range binaryInputCorpus() {
		b.Run(name, func(b *testing.B) {
			b.ReportAllocs()
			b.SetBytes(int64(len(inputs)))
			for iteration := 0; iteration < b.N; iteration++ {
				_ = EncodeInputs(inputs)
			}
		})
	}
}

func BenchmarkEncodeAdaptiveInputs(b *testing.B) {
	for name, inputs := range binaryInputCorpus() {
		b.Run(name, func(b *testing.B) {
			b.ReportAllocs()
			b.SetBytes(int64(len(inputs)))
			for iteration := 0; iteration < b.N; iteration++ {
				if _, err := EncodeInputsAdaptive(inputs); err != nil {
					b.Fatal(err)
				}
			}
		})
	}
}
