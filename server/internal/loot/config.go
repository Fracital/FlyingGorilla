package loot

import (
	"encoding/json"
	"errors"
	"io"
	"strings"
)

// LoadJSON parses an authored loot document. It repeats every check the
// file-backed loader applied, so importing cannot widen what the server would
// previously have accepted.
func LoadJSON(reader io.Reader) (*Config, error) {
	var document struct {
		Source         string   `json:"source"`
		Revision       string   `json:"revision"`
		AllowedItemIDs []string `json:"allowed_item_ids"`
		Tables         []struct {
			ContainerID string `json:"container_id"`
			KeyID       string `json:"key_id"`
			Rewards     []struct {
				ItemID   string `json:"item_id"`
				Quantity int    `json:"quantity"`
				Weight   int64  `json:"weight"`
			} `json:"rewards"`
		} `json:"tables"`
	}
	data, err := io.ReadAll(io.LimitReader(reader, (1<<20)+1))
	if err != nil {
		return nil, err
	}
	if len(data) > 1<<20 {
		return nil, errors.New("loot: configuration exceeds size limit")
	}
	decoder := json.NewDecoder(strings.NewReader(string(data)))
	decoder.DisallowUnknownFields()
	if err := decoder.Decode(&document); err != nil {
		return nil, err
	}
	if decoder.Decode(new(any)) != io.EOF {
		return nil, errors.New("loot: expected one configuration")
	}
	if strings.TrimSpace(document.Source) == "" || !ValidID(document.Revision) ||
		len(document.AllowedItemIDs) == 0 || len(document.AllowedItemIDs) > 1024 ||
		len(document.Tables) == 0 || len(document.Tables) > 128 {
		return nil, errors.New("loot: provenance, revision, allowlist and tables required")
	}
	allowed := make(map[string]bool)
	for _, itemID := range document.AllowedItemIDs {
		if !ValidID(itemID) || allowed[itemID] {
			return nil, errors.New("loot: invalid or duplicate allowed item")
		}
		allowed[itemID] = true
	}
	config := &Config{Source: document.Source, Revision: document.Revision, Tables: make(map[string]Table)}
	for _, table := range document.Tables {
		if !allowed[table.ContainerID] ||
			(table.KeyID != "" && (!allowed[table.KeyID] || table.KeyID == table.ContainerID)) ||
			len(table.Rewards) == 0 || len(table.Rewards) > 1024 {
			return nil, errors.New("loot: invalid table or key")
		}
		if _, exists := config.Tables[table.ContainerID]; exists {
			return nil, errors.New("loot: duplicate container table")
		}
		built := Table{ContainerID: table.ContainerID, KeyID: table.KeyID}
		seen := make(map[string]bool)
		for _, reward := range table.Rewards {
			// Only the two doubling cards are grantable; anything else would mint
			// an item the client has no rules for.
			if (reward.ItemID != "gold_x2" && reward.ItemID != "diamond_x2") || !allowed[reward.ItemID] ||
				seen[reward.ItemID] || reward.ItemID == table.ContainerID || reward.ItemID == table.KeyID ||
				reward.Quantity < 1 || reward.Quantity > 2147483647 ||
				reward.Weight < 1 || reward.Weight > 1000000000 {
				return nil, errors.New("loot: invalid reward")
			}
			seen[reward.ItemID] = true
			built.Rewards = append(built.Rewards, Reward{ItemID: reward.ItemID, Quantity: reward.Quantity, Weight: reward.Weight})
			built.TotalWeight += reward.Weight
		}
		config.Tables[table.ContainerID] = built
	}
	return config, nil
}

// ValidID matches the identifier charset the schema's CHECK constraints enforce.
func ValidID(value string) bool {
	if len(value) == 0 || len(value) > 128 {
		return false
	}
	for _, char := range value {
		if !(char >= 'a' && char <= 'z' || char >= 'A' && char <= 'Z' ||
			char >= '0' && char <= '9' || char == '_' || char == '-' || char == '.') {
			return false
		}
	}
	return true
}
