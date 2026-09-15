package api

import (
	"fg-api/internal/economy"
	"fg-api/internal/skins"
)

type Player struct {
	ID               string `json:"id"`
	DisplayName      string `json:"display_name"`
	ClearedLevel     int    `json:"cleared_level"`
	PlayerRank       int    `json:"player_rank"`
	EndlessBest      int    `json:"endless_best"`
	SlotMachineLevel int    `json:"slot_machine_level"`
	ChestProgress    int    `json:"chest_progress,omitempty"`
}

type StatReply struct {
	Player      Player         `json:"player"`
	EarnedChest *InventoryItem `json:"earned_chest,omitempty"`
}

type MeReply struct {
	Player    Player          `json:"player"`
	Wallet    *economy.Wallet `json:"wallet,omitempty"`
	Skins     *skins.State    `json:"skins,omitempty"`
	ActiveRun bool            `json:"active_run"`
}

type RegistrationReply struct {
	Token  string `json:"token"`
	Player Player `json:"player"`
}

type Entry struct {
	PlayerID    string `json:"player_id"`
	DisplayName string `json:"display_name"`
	Score       int    `json:"score"`
	Position    int    `json:"position"`
}

type apiError struct {
	Status        int
	Code, Message string
}

func (problem *apiError) Error() string            { return problem.Code }
func fault(status int, code, message string) error { return &apiError{status, code, message} }

type playerRecord struct {
	Player          Player
	Items           map[string]InventoryItem
	Consumes        map[string]ConsumeResult
	Opens           map[string]containerReceipt
	Endless         map[string]endlessReceipt
	ClassScores     map[int]int
	HasEndlessScore bool
}

type endlessReceipt struct {
	Score       int
	EarnedChest *InventoryItem
}
type InventoryItem struct {
	ItemID        string `json:"item_id"`
	InstanceID    string `json:"instance_id"`
	RemainingUses int    `json:"remaining_uses"`
}
type ConsumeResult struct {
	InstanceID    string `json:"instance_id"`
	RemainingUses int    `json:"remaining_uses"`
}

type registrationRecord struct {
	Name   string
	Player Player
}
