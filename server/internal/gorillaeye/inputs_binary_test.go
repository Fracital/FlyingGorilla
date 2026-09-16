package gorillaeye

import (
	"bytes"
	"errors"
	"reflect"
	"strings"
	"testing"

	"fg-api/internal/sim"
)

func TestBinaryInputs(t *testing.T) {
	tests := []struct {
		name      string
		inputs    []sim.QuantizedInput
		wantCodec byte
	}{
		{name: "single", inputs: []sim.QuantizedInput{0}, wantCodec: binaryInputsRaw},
		{name: "held", inputs: repeatedInput(300, 42), wantCodec: binaryInputsRLE},
		{name: "smooth", inputs: smoothInputs(300), wantCodec: binaryInputsDelta},
		{name: "alternating", inputs: alternatingInputs(300), wantCodec: binaryInputsRaw},
		{name: "run boundary", inputs: repeatedInput(256, -100), wantCodec: binaryInputsRLE},
	}

	for _, test := range tests {
		t.Run(test.name, func(t *testing.T) {
			encoded, err := EncodeBinaryInputs(test.inputs)
			if err != nil {
				t.Fatalf("encode: %v", err)
			}
			if encoded[1] != test.wantCodec {
				t.Fatalf("codec = %d, want %d; bytes = %d", encoded[1], test.wantCodec, len(encoded))
			}
			decoded, err := DecodeBinaryInputs(encoded, len(test.inputs))
			if err != nil {
				t.Fatalf("decode: %v", err)
			}
			if !reflect.DeepEqual(decoded, test.inputs) {
				t.Fatalf("round trip mismatch\n got: %v\nwant: %v", decoded, test.inputs)
			}
			if len(encoded) > binaryInputsHeader+len(test.inputs) {
				t.Fatalf("adaptive encoding expanded %d inputs to %d bytes", len(test.inputs), len(encoded))
			}
		})
	}
}

func TestBinaryInputsEveryLegalValue(t *testing.T) {
	inputs := make([]sim.QuantizedInput, 0, 402)
	for repeat := 0; repeat < 2; repeat++ {
		for value := -100; value <= 100; value++ {
			inputs = append(inputs, sim.QuantizedInput(value))
		}
	}
	encoded, err := EncodeBinaryInputs(inputs)
	if err != nil {
		t.Fatal(err)
	}
	decoded, err := DecodeBinaryInputs(encoded, len(inputs))
	if err != nil {
		t.Fatal(err)
	}
	if !reflect.DeepEqual(decoded, inputs) {
		t.Fatal("legal input range did not round trip")
	}
}

func TestDecodeBinaryInputs(t *testing.T) {
	valid, err := EncodeBinaryInputs(smoothInputs(17))
	if err != nil {
		t.Fatal(err)
	}
	tests := []struct {
		name    string
		encoded []byte
		limit   int
		want    error
	}{
		{name: "short header", encoded: []byte{1, 0, 0}, limit: 10, want: ErrBinaryInputsMalformed},
		{name: "version", encoded: []byte{2, 0, 0, 1, 0}, limit: 1, want: ErrBinaryInputsUnsupported},
		{name: "codec", encoded: []byte{1, 99, 0, 1, 0}, limit: 1, want: ErrBinaryInputsUnsupported},
		{name: "empty", encoded: []byte{1, 0, 0, 0}, limit: 1, want: ErrBinaryInputsEmpty},
		{name: "over limit", encoded: valid, limit: 16, want: ErrInputsTooLong},
		{name: "raw short", encoded: []byte{1, 0, 0, 2, 0}, limit: 2, want: ErrBinaryInputsMalformed},
		{name: "raw out of range", encoded: []byte{1, 0, 0, 1, 127}, limit: 1, want: ErrBinaryInputsMalformed},
		{name: "rle zero run", encoded: []byte{1, 1, 0, 1, 0, 0}, limit: 1, want: ErrBinaryInputsMalformed},
		{name: "rle odd", encoded: []byte{1, 1, 0, 1, 1}, limit: 1, want: ErrBinaryInputsMalformed},
		{name: "noncanonical rle split", encoded: []byte{1, 1, 1, 44, 45, 25, 255, 25}, limit: 300, want: ErrBinaryInputsMalformed},
		{name: "noncanonical raw hold", encoded: []byte{1, 0, 0, 3, 5, 5, 5}, limit: 3, want: ErrBinaryInputsMalformed},
		{name: "noncanonical delta width", encoded: []byte{1, 2, 0, 2, 0, 0x14, 0}, limit: 2, want: ErrBinaryInputsMalformed},
		{name: "delta nonzero padding", encoded: []byte{1, 2, 0, 2, 0, 0x11, 0xfe}, limit: 2, want: ErrBinaryInputsMalformed},
		{name: "delta truncated", encoded: valid[:len(valid)-1], limit: 17, want: ErrBinaryInputsMalformed},
		{name: "delta trailing", encoded: append(append([]byte(nil), valid...), 0), limit: 17, want: ErrBinaryInputsMalformed},
	}
	for _, test := range tests {
		t.Run(test.name, func(t *testing.T) {
			if _, err := DecodeBinaryInputs(test.encoded, test.limit); !errors.Is(err, test.want) {
				t.Fatalf("error = %v, want %v", err, test.want)
			}
		})
	}
}

func TestEncodeBinaryInputsRejectsInvalidValues(t *testing.T) {
	if _, err := EncodeBinaryInputs(nil); !errors.Is(err, ErrBinaryInputsEmpty) {
		t.Fatalf("empty error = %v", err)
	}
	if _, err := EncodeBinaryInputs([]sim.QuantizedInput{101}); !errors.Is(err, ErrBinaryInputsMalformed) {
		t.Fatalf("range error = %v", err)
	}
}

func TestEncodedInputCorpusSizes(t *testing.T) {
	for name, inputs := range binaryInputCorpus() {
		encoded, err := EncodeBinaryInputs(inputs)
		if err != nil {
			t.Fatalf("%s: %v", name, err)
		}
		t.Logf("%s: codec=%d ticks=%d binary=%d legacy_base64=%d", name, encoded[1], len(inputs), len(encoded), len(EncodeInputs(inputs)))
		if len(encoded) > binaryInputsHeader+len(inputs) {
			t.Fatalf("%s expanded beyond raw ceiling", name)
		}
	}
}

func TestAdaptiveInputsUseShortestEncoding(t *testing.T) {
	for name, inputs := range binaryInputCorpus() {
		encoded, err := EncodeInputsAdaptive(inputs)
		if err != nil {
			t.Fatalf("%s: encode: %v", name, err)
		}
		decoded, err := DecodeInputs(encoded, len(inputs))
		if err != nil {
			t.Fatalf("%s: decode: %v", name, err)
		}
		if !reflect.DeepEqual(decoded, inputs) {
			t.Fatalf("%s: adaptive round trip mismatch", name)
		}
		legacy := EncodeInputs(inputs)
		if len(encoded) > len(legacy) {
			t.Fatalf("%s: adaptive size %d exceeds legacy size %d", name, len(encoded), len(legacy))
		}
		if name == "held" && encoded != legacy {
			t.Fatal("held input should retain smaller legacy RLE")
		}
		if name == "smooth" && !strings.HasPrefix(encoded, adaptiveInputsPrefix) {
			t.Fatal("smooth input should use adaptive binary encoding")
		}
	}
}

func FuzzDecodeBinaryInputs(f *testing.F) {
	for _, inputs := range binaryInputCorpus() {
		encoded, err := EncodeBinaryInputs(inputs)
		if err != nil {
			f.Fatal(err)
		}
		f.Add(encoded)
	}
	f.Add([]byte{})
	f.Add([]byte{1, 2, 0, 1, 0})

	f.Fuzz(func(t *testing.T, encoded []byte) {
		decoded, err := DecodeBinaryInputs(encoded, 300)
		if err != nil {
			return
		}
		canonical, err := EncodeBinaryInputs(decoded)
		if err != nil {
			t.Fatalf("re-encode accepted frame: %v", err)
		}
		if !bytes.Equal(canonical, encoded) {
			t.Fatalf("accepted noncanonical frame: %x; canonical: %x", encoded, canonical)
		}
	})
}

func binaryInputCorpus() map[string][]sim.QuantizedInput {
	return map[string][]sim.QuantizedInput{
		"held":        repeatedInput(300, 25),
		"keyboard":    steppedInputs(300),
		"smooth":      smoothInputs(300),
		"alternating": alternatingInputs(300),
		"short_final": smoothInputs(37),
	}
}

func repeatedInput(count int, value sim.QuantizedInput) []sim.QuantizedInput {
	inputs := make([]sim.QuantizedInput, count)
	for index := range inputs {
		inputs[index] = value
	}
	return inputs
}

func alternatingInputs(count int) []sim.QuantizedInput {
	inputs := make([]sim.QuantizedInput, count)
	for index := range inputs {
		if index%2 == 0 {
			inputs[index] = -100
		} else {
			inputs[index] = 100
		}
	}
	return inputs
}

func steppedInputs(count int) []sim.QuantizedInput {
	values := [...]sim.QuantizedInput{-100, 0, 100, 0}
	inputs := make([]sim.QuantizedInput, count)
	for index := range inputs {
		inputs[index] = values[(index/30)%len(values)]
	}
	return inputs
}

func smoothInputs(count int) []sim.QuantizedInput {
	inputs := make([]sim.QuantizedInput, count)
	value := -100
	direction := 1
	for index := range inputs {
		inputs[index] = sim.QuantizedInput(value)
		value += direction
		if value == 100 || value == -100 {
			direction = -direction
		}
	}
	return inputs
}
