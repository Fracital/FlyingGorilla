package economy

import "testing"

func TestNormalizeAndCompare(t *testing.T) {
	if got := normalize(Value{Base: 1000, KPower: 0}); got != (Value{Base: 1, KPower: 1}) {
		t.Fatalf("normalize carry: %+v", got)
	}
	if compare(Value{Base: 2, KPower: 1}, Value{Base: 999, KPower: 0}) <= 0 {
		t.Fatal("higher power should compare greater")
	}
}

func TestAddAndSubtractAcrossPowers(t *testing.T) {
	got := add(Value{Base: 999, KPower: 0}, Value{Base: 2, KPower: 0})
	if got != (Value{Base: 1.001, KPower: 1}) {
		t.Fatalf("add normalization: %+v", got)
	}
	got, err := subtract(Value{Base: 1.5, KPower: 1}, Value{Base: 500, KPower: 0})
	if err != nil || got != (Value{Base: 1, KPower: 1}) {
		t.Fatalf("cross-power subtraction: %+v, %v", got, err)
	}
	if _, err := subtract(Value{Base: 1, KPower: 0}, Value{Base: 2, KPower: 0}); err != ErrInsufficientBalance {
		t.Fatalf("underflow error: %v", err)
	}
}

func TestAmountRejectsUnnormalizedOrNonFiniteValues(t *testing.T) {
	for _, value := range []Value{{Base: 0, KPower: 0}, {Base: 1000, KPower: 0}, {Base: 1, KPower: -1}} {
		if validValue(value) {
			t.Fatalf("accepted invalid value: %+v", value)
		}
	}
}
