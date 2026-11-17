#!/bin/bash
set -euo pipefail

# fg is CT 206 on divide (172.16.5.206, ssh alias "fg" with ProxyJump root@91.199.82.174); giftshop retired 2026-11-17.
target_host="${TARGET_HOST:-fg}"
target_dir="${TARGET_DIR:-/opt/fg-api}"
config_dir="${CONFIG_DIR:-/etc/fg-api}"
health_url="${HEALTH_URL:-http://127.0.0.1:8787/readyz}"

cd "$(dirname "$0")/.."

# Build into a staging binary so a failed build never overwrites a good local one,
# and the remote active binary is only ever replaced atomically (see cutover below).
staging_bin="fg-api.deploy"
staging_loot_bin="fg-loot-import.deploy"
trap 'rm -f "${staging_bin}" "${staging_loot_bin}"' EXIT
CGO_ENABLED=0 GOOS=linux GOARCH=amd64 go build -trimpath -o "${staging_bin}" ./cmd/fg-api
CGO_ENABLED=0 GOOS=linux GOARCH=amd64 go build -trimpath -o "${staging_loot_bin}" ./cmd/fg-loot-import

# Collect artifacts. The loot tables are optional so a deploy still works with chest
# opening disabled, and the environment file is never shipped: it holds host config.
# sim-v1.json is required: GorillaEye refuses to start without it.
files=("${staging_bin}" "${staging_loot_bin}" deploy/fg-api.service deploy/publish_latest.py config/sim-v1.json)
for optional in config/loot-replacement-v1.json config/loot-tiers-v1.json; do
	[[ -e "${optional}" ]] && files+=("${optional}")
done

# Single SSH connection: stream every artifact in one compressed tar, unpack into a
# staging tree while the service keeps serving, then atomically cut over and restart.
tar -cz --transform "s|^${staging_bin}\$|fg-api|" --transform "s|^${staging_loot_bin}\$|fg-loot-import|" "${files[@]}" |
	ssh "${target_host}" "
		set -e
		mkdir -p '${target_dir}/.staging' '${config_dir}'
		tar -xz -C '${target_dir}/.staging'
		# Back up the live binary so a failed health check can be rolled back by hand.
		[ -e '${target_dir}/fg-api' ] && cp -f '${target_dir}/fg-api' '${target_dir}/fg-api.previous'
		install -o root -g root -m 0755 '${target_dir}/.staging/fg-api' '${target_dir}/fg-api.incoming'
		install -o root -g root -m 0755 '${target_dir}/.staging/fg-loot-import' '${target_dir}/fg-loot-import'
		install -o root -g root -m 0644 '${target_dir}/.staging/deploy/publish_latest.py' '${target_dir}/publish_latest.py'
		install -o root -g root -m 0644 '${target_dir}/.staging/deploy/fg-api.service' /etc/systemd/system/fg-api.service
		for loot in '${target_dir}'/.staging/config/*.json; do
			[ -e "\${loot}" ] && install -o root -g root -m 0644 "\${loot}" '${config_dir}/'
		done
		rm -rf '${target_dir}/.staging'
		mv -f '${target_dir}/fg-api.incoming' '${target_dir}/fg-api'
		systemctl daemon-reload
		systemctl restart fg-api
		# Give the unit a moment to fault-exit on a bad binary or missing environment file.
		sleep 2
		systemctl is-active --quiet fg-api
		curl --fail --silent --show-error --max-time 10 '${health_url}' >/dev/null
	"

echo "deploy: ${target_host} restarted fg-api; service active and ${health_url} ready."
echo "deploy: rollback with 'mv -f ${target_dir}/fg-api.previous ${target_dir}/fg-api && systemctl restart fg-api'."
