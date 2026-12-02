#!/usr/bin/env bash
# Builds TribalGatherings and starts a game with the current build, for playing by hand.
#
# Usage: ./play.sh [version] [game args...]
#   ./play.sh                 1.7, at the main menu
#   ./play.sh 1.6
#   ./play.sh 1.7 -quicktest  straight into a generated colony
#
# Environment (or local.env in this directory, gitignored, for paths on this machine;
# start from local.env.example):
#   RIMWORLD_COPIES  runnable game copies, one dir per version, with steam_appid.txt
#                    removed (see Tests/rimworld-env.sh)
#   PLAY_OUT         profile, saves, and logs, kept between sessions (default: Tests/out/play)
#   PLAY_FRESH=1     start from an empty profile
#   PLAY_DISPLAY     screen (default: your $DISPLAY, with audio), or, for checking the
#                    script without a window: gamescope (1.6, a private display on the
#                    GPU), offscreen (1.7, or gamescope on 1.6), or xvfb (1.6, software)
#
# The game runs in a window on your display, in isolation: its own HOME and data
# folder under PLAY_OUT/<version>/, without Steam (see Tests/rimworld-env.sh). The
# current build, staged in Tests/out/build (Tests/build.sh), is linked into the copy's
# Mods/ folder while the game runs.
set -euo pipefail

ROOT=$(cd "$(dirname "$0")" && pwd)
VERSION=1.7
if [ $# -gt 0 ] && [[ $1 =~ ^1\.[0-9]+$ ]]; then
	VERSION=$1
	shift
fi
PLAY_OUT=${PLAY_OUT:-$ROOT/Tests/out/play}

source "$ROOT/Tests/rimworld-env.sh"
source "$ROOT/Tests/build.sh"

# Mods to activate after Core, in load order, as packageId=path. Add dependencies here
# and any other mods the current work is being tried with, with machine-specific paths
# from the environment or local.env, for example
#   "brrainz.harmony=$RIMWORLD_WORKSHOP/2009463077"
# where RIMWORLD_WORKSHOP is Steam's steamapps/workshop/content/294100.
MODS=(
	"brrainz.harmony=${RIMWORLD_WORKSHOP:?set RIMWORLD_WORKSHOP in local.env}/2009463077"
	"oskarpotocki.vanillafactionsexpanded.core=$RIMWORLD_WORKSHOP/2023507013"
	"oskarpotocki.vfe.tribals=$RIMWORLD_WORKSHOP/3079786283"
	"sparr.tribalgatherings=$TG_BUILD"
)

tg_build

copy=$(rw_copy "$VERSION")
copyname=$(basename "$copy")
run=$PLAY_OUT/$copyname
[ "${PLAY_FRESH:-0}" = 1 ] && rm -rf "$run"

trap rw_cleanup EXIT
rw_prepare "$copy" "$run" "${MODS[@]}"
echo "RimWorld $copyname with: ${MODS[*]%%=*}"
echo "saves in $run/data/Saves, log in $run/Player.log after exit"
status=0
rw_launch "$copy" "$run" "${PLAY_DISPLAY:-screen}" 0 -savedatafolder="$run/data" "$@" || status=$?
exit "$status"
