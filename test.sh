#!/usr/bin/env bash
# Runs TribalGatherings' in-game tests (Tests/TribalGatherings.GameTests) for each target version,
# and prints each test's results. Each launch runs several scenarios, returning to the main menu
# between them; tests that need other mods, or a save from a launch with other mods, add launches.
#
# Usage: ./test.sh [1.7] [1.6] [-- test...]     (default: both versions, every test)
#
# Tests, each in a new quicktest colony unless it loads a save:
#   gathering      the Tribal gathering command, the gathering, its outcome, research, memories,
#                  the cooldown, and the "Need research bench" alert
#   solo           the same with one colonist
#   prioritized    one colonist with a prioritized cooking order, which the gathering clears
#   dialog         research finishing one project, then several at once, opens no completion
#                  dialog, as in VFE Tribals' ritual
#   advance        Advance to neolithic: disabled until the research is done, VFE Tribals'
#                  description, then the tech level, cornerstone point, and letter; a second
#                  press starts nothing
#   early          the organizer drafted during the opening calls it off with no outcome; killed
#                  after it, the outcome comes, scaled for ending early; each gives the reason
#   multi          two spots' commands pressed in one click start one gathering; the wild man
#                  and farm animals outcomes (they join, with VFE Tribals' letters)
#   joiner         with Progression: Core, its prompt before a wild man joins: accepted, he
#                  joins with VFE Tribals' letter; rejected, he is discarded; with its
#                  setting off, he joins at once
#   faster         with Progression: Core, its faster gatherings setting: half the duration and
#                  cooldown, era advancements unchanged, the schedule every 12 hours, and VFE
#                  Tribals' values (and a daily schedule) with it off
#   area           no organizer when the spot is outside every colonist's allowed area; one
#                  colonist allowed there organizes it, and it is not called off
#   rightclick     a real right-click (xdotool) on the disabled command opens the schedule menu;
#                  needs a display, so it is skipped on 1.7 unless GAME_DISPLAY=gamescope
#   schedule       the right-click schedule: starting by itself, a skipped day (a load
#                  during its retries keeps them), stopping, and ending past Neolithic or
#                  without its spot
#   schedule-auto  with VFE Tribals Auto Gathering: its schedule is taken over
#   reload         VFE's ritual precepts, as in an old save, removed on load and not back after
#   add            a VFE Tribals game saved without this mod, then loaded with it
#   remove         a game saved with this mod and a schedule, then loaded without it
#   remove-busy    the same, saved mid-gathering: a known limitation (the gathering's colonists
#                  are left in a lord the game cannot load), reported, not checked
#
# Environment (or local.env in this directory, gitignored; start from local.env.example):
#   RIMWORLD_COPIES    runnable game copies, one dir per version (see Tests/rimworld-env.sh)
#   RIMWORLD_WORKSHOP  Steam's steamapps/workshop/content/294100, for the mods below
#   TEST_OUT           run output (default: Tests/out)
#   SKIP_BUILD=1       use the current builds, for runs of several versions at once
#   GAME_TIMEOUT       seconds before a launch is killed (default: 1800)
#   GAME_DISPLAY       headless (default; 1.6 uses gamescope), offscreen, gamescope, xvfb, or
#                      screen; see Tests/rimworld-env.sh
#
# Runs never touch the real profile or Steam; see Tests/rimworld-env.sh.
set -euo pipefail

ROOT=$(cd "$(dirname "$0")" && pwd)
OUT=${TEST_OUT:-$ROOT/Tests/out}
GAME_TIMEOUT=${GAME_TIMEOUT:-1800}
VERSIONS=()
while [ $# -gt 0 ] && [ "$1" != -- ]; do VERSIONS+=("$1"); shift; done
[ "${1:-}" = -- ] && shift
TESTS=("$@")
[ ${#VERSIONS[@]} -gt 0 ] || VERSIONS=(1.7 1.6)
[ ${#TESTS[@]} -gt 0 ] || TESTS=(gathering solo prioritized dialog advance early multi joiner faster area rightclick schedule schedule-auto reload add remove remove-busy)

source "$ROOT/Tests/rimworld-env.sh"
source "$ROOT/Tests/build.sh"
W=${RIMWORLD_WORKSHOP:?set RIMWORLD_WORKSHOP in local.env}
GAMETESTS=$ROOT/Tests/TribalGatherings.GameTests

BASE=(
	"brrainz.harmony=$W/2009463077"
	"oskarpotocki.vanillafactionsexpanded.core=$W/2023507013"
	"oskarpotocki.vfe.tribals=$W/3079786283"
)
AUTO="sk.tribalsautogathering=$W/3781460271"
PROGRESSION="ferny.progressioncore=$W/3301868772"
MOD="sparr.tribalgatherings=$TG_BUILD"

# The harness's scenarios for each test, in the launches below.
steps() {
	case $1 in
	add) echo save-without load-into ;;
	remove) echo save-with-idle load-without ;;
	remove-busy) echo save-with load-without-busy ;;
	*) echo "$1" ;;
	esac
}
# The launches, in order: a name, the mods after BASE (mod, auto, progression, or none), and
# the scenarios each can run. A save is made in an earlier launch than the one that loads it.
LAUNCHES=(
	"without:none:save-without"
	"with:mod:gathering solo prioritized dialog advance early multi area rightclick schedule reload load-into save-with-idle save-with"
	"removed:none:load-without load-without-busy"
	"auto:auto:schedule-auto"
	"progression:progression:joiner faster"
)

for t in "${TESTS[@]}"; do
	for s in $(steps "$t"); do
		printf '%s\n' "${LAUNCHES[@]}" | grep -qw -- "$s" || { echo "unknown test $t" >&2; exit 2; }
	done
done

echo "== build"
if [ "${SKIP_BUILD:-0}" != 1 ]; then
	tg_build
	nice -n 19 dotnet build -c Release -v quiet -nologo -p:RIMWORLD_WORKSHOP="$W" "$GAMETESTS/Source/TribalGatherings.GameTests.csproj"
fi

trap rw_cleanup EXIT

# launch <copy> <run dir> <name> <mods: mod|auto|progression|none> <scenario>...
launch() {
	local copy=$1 run=$2 name=$3 with=$4 status=0 try; shift 4
	local list mods=("${BASE[@]}")
	list=$(IFS=,; echo "$*")
	case $with in
	mod) mods+=("$MOD") ;;
	auto) mods+=("$AUTO" "$MOD") ;;
	progression) mods+=("$PROGRESSION" "$MOD") ;;
	esac
	mods+=("sparr.tribalgatherings.gametests=$GAMETESTS")
	rw_prepare "$copy" "$run" "${mods[@]}"
	for try in 1 2; do
		for s in "$@"; do rm -f "$run/report-$s.txt"; done
		rm -f "$run/Player.log"
		status=0
		rw_launch "$copy" "$run" "${GAME_DISPLAY:-headless}" "$GAME_TIMEOUT" -savedatafolder="$run/data" \
			-tgtest="$list" -tgreport="$run" || status=$?
		[ -f "$run/Player.log" ] && mv "$run/Player.log" "$run/Player-$name.log"
		[ "$rw_steam_ok" = 1 ] || break
		# 1.6 sometimes crashes in Mono's incremental garbage collector while it reads the mods'
		# XML on several threads, before this mod's code runs (see AGENTS.md).
		if grep -q 'Caught fatal signal' "$run/Player-$name.log" 2>/dev/null && ! grep -q '\[TGTest\]' "$run/Player-$name.log"; then
			echo "  the game crashed while starting, before the tests loaded; trying again"
			cp "$run/Player-$name.log" "$run/Player-$name-crash$try.log"
			cp "$run/stdout.txt" "$run/stdout-$name-crash$try.txt"
			continue
		fi
		break
	done
	rw_cleanup
	[ "$rw_steam_ok" = 1 ] || return 1
	[ "$status" = 0 ] || echo "  game exit status $status; see $run/Player-$name.log"
}

failed=0
for v in "${VERSIONS[@]}"; do
	copy=$(rw_copy "$v")
	copyname=$(basename "$copy")
	run=$OUT/$copyname
	rm -rf "$run"
	wanted=" "
	for t in "${TESTS[@]}"; do wanted+="$(steps "$t") "; done
	for l in "${LAUNCHES[@]}"; do
		IFS=: read -r name with scenarios <<<"$l"
		todo=()
		for s in $scenarios; do [[ $wanted == *" $s "* ]] && todo+=("$s"); done
		[ ${#todo[@]} -gt 0 ] || continue
		echo "== $copyname: launch $name: ${todo[*]}"
		launch "$copy" "$run" "$name" "$with" "${todo[@]}" || { echo "FAIL launch $name"; failed=$((failed + 1)); }
	done
	for t in "${TESTS[@]}"; do
		echo "== $copyname: $t"
		for s in $(steps "$t"); do
			r=$run/report-$s.txt
			if [ ! -f "$r" ]; then
				echo "  FAIL $s: no report; see the launch's log in $run"
				failed=$((failed + 1))
				continue
			fi
			grep -v '^INFO' "$r" | sed "s/^/  /"
			if grep -q '^FAIL' "$r" || ! grep -q '^DONE' "$r"; then failed=$((failed + 1)); fi
		done
	done
done
if [ $failed -gt 0 ]; then
	echo "== $failed failures"
	exit 1
fi
echo "== all tests passed"
