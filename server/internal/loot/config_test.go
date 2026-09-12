package loot

import (
	"strings"
	"testing"
)

const replacementV1 = `{
  "source": "user-authorized replacement for lost loot table; new balance, not original",
  "revision": "replacement-2026-09-08-v1",
  "allowed_item_ids": ["chest_0", "gold_x2", "diamond_x2"],
  "tables": [
    {
      "container_id": "chest_0",
      "key_id": "",
      "rewards": [
        {"item_id": "gold_x2", "quantity": 1, "weight": 70},
        {"item_id": "diamond_x2", "quantity": 1, "weight": 30}
      ]
    }
  ]
}`

func TestLoadJSONPreservesShippedRevision(t *testing.T) {
	config, err := LoadJSON(strings.NewReader(replacementV1))
	if err != nil {
		t.Fatalf("LoadJSON: %v", err)
	}
	if config.Revision != "replacement-2026-09-08-v1" {
		t.Fatalf("revision = %q", config.Revision)
	}
	table, err := config.Table("chest_0")
	if err != nil {
		t.Fatalf("Table: %v", err)
	}
	if table.TotalWeight != 100 {
		t.Fatalf("total weight = %d, want 100", table.TotalWeight)
	}
	if _, err := config.Table("chest_1"); err != ErrUnknownContainer {
		t.Fatalf("unknown container err = %v", err)
	}
}

// Every weight position must map to the authored 70/30 split.
func TestSelectRewardCoversEveryPositionExactly(t *testing.T) {
	config, err := LoadJSON(strings.NewReader(replacementV1))
	if err != nil {
		t.Fatalf("LoadJSON: %v", err)
	}
	table := config.Tables["chest_0"]
	counts := make(map[string]int)
	for position := int64(0); position < table.TotalWeight; position++ {
		reward, err := table.SelectReward(position)
		if err != nil {
			t.Fatalf("SelectReward(%d): %v", position, err)
		}
		counts[reward.ItemID]++
	}
	if counts["gold_x2"] != 70 || counts["diamond_x2"] != 30 {
		t.Fatalf("distribution = %v, want gold 70 / diamond 30", counts)
	}
	for _, position := range []int64{-1, table.TotalWeight, table.TotalWeight + 1} {
		if _, err := table.SelectReward(position); err == nil {
			t.Fatalf("SelectReward(%d) accepted an out-of-range draw", position)
		}
	}
}

func TestLoadJSONRejectsUnsafeDocuments(t *testing.T) {
	cases := map[string]string{
		"raw_currency_even_allowlisted": strings.ReplaceAll(replacementV1, "gold_x2", "gold"),
		"unknown_field":                 strings.Replace(replacementV1, `"source":`, `"surprise": 1, "source":`, 1),
		"missing_provenance":            strings.Replace(replacementV1, `"source": "user-authorized replacement for lost loot table; new balance, not original"`, `"source": "  "`, 1),
		"zero_weight":                   strings.Replace(replacementV1, `"weight": 70`, `"weight": 0`, 1),
		"overlarge_weight":              strings.Replace(replacementV1, `"weight": 70`, `"weight": 1000000001`, 1),
		"zero_quantity":                 strings.Replace(replacementV1, `"quantity": 1, "weight": 70`, `"quantity": 0, "weight": 70`, 1),
		"container_not_allowlisted":     strings.Replace(replacementV1, `"allowed_item_ids": ["chest_0", "gold_x2", "diamond_x2"]`, `"allowed_item_ids": ["gold_x2", "diamond_x2"]`, 1),
		"key_equals_container":          strings.Replace(replacementV1, `"key_id": ""`, `"key_id": "chest_0"`, 1),
		"key_not_allowlisted":           strings.Replace(replacementV1, `"key_id": ""`, `"key_id": "skeleton_key"`, 1),
		"bad_revision_charset":          strings.Replace(replacementV1, `replacement-2026-09-08-v1`, `bad revision!`, 1),
		"empty_tables":                  strings.Replace(replacementV1, `"tables": [`, `"tables": [] , "ignored": [`, 1),
		"trailing_second_document":      replacementV1 + replacementV1,
	}
	for name, document := range cases {
		t.Run(name, func(t *testing.T) {
			if _, err := LoadJSON(strings.NewReader(document)); err == nil {
				t.Fatal("accepted a document that must be rejected")
			}
		})
	}
}

func TestLoadJSONRejectsDuplicateRewardItem(t *testing.T) {
	document := strings.Replace(replacementV1,
		`{"item_id": "diamond_x2", "quantity": 1, "weight": 30}`,
		`{"item_id": "gold_x2", "quantity": 1, "weight": 30}`, 1)
	if _, err := LoadJSON(strings.NewReader(document)); err == nil {
		t.Fatal("accepted duplicate reward items")
	}
}

func TestValidIDCharset(t *testing.T) {
	for _, value := range []string{"chest_0", "gold_x2", "a-b.c", strings.Repeat("a", 128)} {
		if !ValidID(value) {
			t.Fatalf("ValidID(%q) = false", value)
		}
	}
	for _, value := range []string{"", " ", "has space", "quote'", "semi;colon", strings.Repeat("a", 129)} {
		if ValidID(value) {
			t.Fatalf("ValidID(%q) = true", value)
		}
	}
}
