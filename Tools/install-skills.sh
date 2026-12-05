#!/bin/sh
set -eu
cd "$(dirname "$0")/.."
exec python3 Setup/setup.py --install-tools "$@"
