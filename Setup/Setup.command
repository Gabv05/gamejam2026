#!/bin/sh
cd "$(dirname "$0")/.." || exit 1
python3 Setup/setup.py --install-tools "$@"
result=$?
echo "Setup finished with exit code $result. Press Enter to close."
read answer
exit "$result"
