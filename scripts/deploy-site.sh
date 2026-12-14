#!/usr/bin/env bash
# Publishes docs/ to cachy, where nginx serves it on 127.0.0.1:8090 behind the playit tunnel.
# GitHub Pages keeps serving the same folder from the repo.
set -euo pipefail
cd "$(dirname "$0")/../docs"
rsync -rt --delete ./ civilian_bird2@cachy:/srv/rede-eternal/
echo "site published"
