// Package schema embeds the complete canonical PostgreSQL schema.
package schema

import "embed"

// FS contains the schema modules applied together to an empty database.
//
//go:embed *.sql
var FS embed.FS
