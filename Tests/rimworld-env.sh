# Shared by test.sh and play.sh: launching a game copy in isolation. Source, don't run.
#
# Every launch gets a fresh or dedicated HOME, XDG_CONFIG_HOME, and -savedatafolder,
# so the user's real profile is never read or written, and the Steam API cannot find
# the client (~/.steam) and the game runs without Steam. A copy containing
# steam_appid.txt is refused, and a launch fails if Steam's gameprocess_log.txt gains
# a line for app 294100.

# Paths that differ between machines come from the environment, or from local.env in
# the mod root (gitignored), which the caller's $ROOT locates:
#   RIMWORLD_COPIES    runnable game copies, one dir per version (1.7.5021/, 1.6.4871/),
#                      with steam_appid.txt removed
#   STEAM_PROCESS_LOG  Steam's gameprocess_log.txt, if not in the default Steam data dir
if [ -f "$ROOT/local.env" ]; then
	# shellcheck source=/dev/null
	source "$ROOT/local.env"
fi
RW_COPIES=${RIMWORLD_COPIES:-}
RW_STEAM_LOG=${STEAM_PROCESS_LOG:-${XDG_DATA_HOME:-$HOME/.local/share}/Steam/logs/gameprocess_log.txt}
RW_MEMORY_MAX=${RW_MEMORY_MAX:-8G}

rw_links=()
rw_xvfb_pid=
rw_inside=()
rw_gamescope_runtime=
rw_short_home=
rw_steam_ok=   # set by rw_launch: 1 if Steam logged nothing for app 294100

# Newest directory in $1 named $2.* (e.g. rw_newest "$RIMWORLD_COPIES" 1.7 -> 1.7.5021).
rw_newest() {
	find "$1" -maxdepth 1 -mindepth 1 -type d -name "$2.*" -printf '%f\n' | sort -V | tail -n 1
}

# The newest game copy for a version (rw_copy 1.7 -> $RIMWORLD_COPIES/1.7.5021).
rw_copy() {
	if [ -z "$RW_COPIES" ]; then
		echo "Set RIMWORLD_COPIES (in the environment or local.env) to a directory of runnable game copies, one per version, with steam_appid.txt removed." >&2
		return 1
	fi
	local name
	name=$(rw_newest "$RW_COPIES" "$1")
	[ -n "$name" ] || { echo "no $1 copy in $RW_COPIES" >&2; return 1; }
	echo "$RW_COPIES/$name"
}

rw_steam_lines() { if [ -f "$RW_STEAM_LOG" ]; then wc -l < "$RW_STEAM_LOG"; else echo 0; fi; }

rw_cleanup() {
	local l
	for l in "${rw_links[@]}"; do [ -L "$l" ] && rm -f "$l"; done
	rw_links=()
	if [ -n "$rw_xvfb_pid" ]; then kill "$rw_xvfb_pid" 2>/dev/null || true; rw_xvfb_pid=; fi
	if [ -n "$rw_gamescope_runtime" ]; then rm -rf "$rw_gamescope_runtime"; rw_gamescope_runtime=; fi
	if [ -n "$rw_short_home" ]; then rm -f "$rw_short_home/h"; rmdir "$rw_short_home"; rw_short_home=; fi
}

# rw_prepare <copy> <run dir> <packageId=path>...
# Writes <run dir>/data/Config/ModsConfig.xml activating Core and the given mods in
# order, and links each mod into the copy's Mods/ folder until rw_cleanup.
rw_prepare() {
	local copy=$1 run=$2; shift 2
	if [ -e "$copy/steam_appid.txt" ]; then
		echo "$copy/steam_appid.txt exists; refusing to launch a copy that would connect to Steam" >&2
		return 1
	fi
	mkdir -p "$run/home/.config" "$run/home/.local/share" "$run/data/Config" "$copy/Mods"
	local spec id path link active="    <li>ludeon.rimworld</li>"
	for spec in "$@"; do
		id=${spec%%=*}
		path=${spec#*=}
		[ -f "$path/About/About.xml" ] || { echo "$path is not a mod (no About/About.xml)" >&2; return 1; }
		active+=$'\n'"    <li>$id</li>"
		link=$copy/Mods/$id
		if [ -e "$link" ] && [ ! -L "$link" ]; then
			echo "$link exists and is not a link" >&2
			return 1
		fi
		rw_links+=("$link")
		ln -sfn "$path" "$link"
	done
	cat > "$run/data/Config/ModsConfig.xml" <<-EOF
		<?xml version="1.0" encoding="utf-8"?>
		<ModsConfigData>
		  <version>$(cat "$copy/Version.txt")</version>
		  <activeMods>
		$active
		  </activeMods>
		  <knownExpansions />
		</ModsConfigData>
	EOF
}

# rw_launch <copy> <run dir> <display mode> <timeout seconds, 0 for none> <game args>...
# Display mode: headless (1.7 only, no GUI pass), offscreen (1.7 renders without a window;
# 1.6 runs in gamescope, or on xvfb without it), gamescope (1.6: a private display rendered
# on the GPU, in headless gamescope), xvfb (a private display with software rendering, 1.6
# only), or screen (the user's $DISPLAY, with audio). Runs the game in the foreground and returns its exit status,
# or 1 if Steam tracked it (check rw_steam_ok to tell the two apart).
# Output goes to <run dir>/stdout.txt and the log is copied to <run dir>/Player.log.
rw_launch() {
	local copy=$1 run=$2 mode=$3 timeout=$4; shift 4
	local exe gameenv args=("$@") home=$run/home
	# 1.6 (Unity 2022.3) reads ALSA's config at startup, building "$HOME/.asoundrc" in a
	# 128-byte buffer. A longer path is cut short, and when the cut ends on an existing
	# directory, the game reads it forever. A long HOME is passed as a short link instead.
	if [ ! -f "$copy/RimWorld.dll" ] && [ $(( ${#home} + 10 )) -gt 127 ]; then
		# A retried launch reuses the link from the first try.
		[ -n "$rw_short_home" ] || rw_short_home=$(mktemp -d /tmp/rw-home.XXXXXX) || return 1
		ln -sfn "$home" "$rw_short_home/h"
		home=$rw_short_home/h
	fi
	gameenv=(PATH=/usr/bin:/bin HOME="$home" XDG_CONFIG_HOME="$run/home/.config"
		XDG_DATA_HOME="$run/home/.local/share" LANG=C.UTF-8)
	if [ -x "$copy/RimWorld" ] && [ -f "$copy/RimWorld.dll" ]; then
		exe=./RimWorld
		args=(-NoCrashDialog "${args[@]}")
		if [ "$mode" = offscreen ]; then
			# Renders frames, GUI included, on the GPU without a window (Waylith's offscreen backend).
			gameenv+=(WAYLITH_BACKEND=Offscreen)
			mode=offscreen17
		elif [ "$mode" = xvfb ]; then
			# 1.7 renders with Vulkan, and the GPU cannot present to an Xvfb display.
			echo "1.7 cannot run on Xvfb; use headless or screen" >&2
			return 1
		fi
	else
		exe=./RimWorldLinux
		if [ "$mode" = headless ] || [ "$mode" = offscreen ]; then
			if command -v gamescope > /dev/null; then mode=gamescope; else mode=xvfb; fi
		fi
	fi
	case $mode in
	headless)
		args=(-Headless "${args[@]}")
		;;
	offscreen17)
		;;
	gamescope)
		# The game renders on the GPU into gamescope's own X server (Xwayland), which presents
		# to nothing. Gamescope gets a private runtime dir; the game, started inside it, gets
		# only gamescope's DISPLAY besides its own environment. Gamescope exits with the game.
		command -v gamescope > /dev/null || { echo "gamescope is not installed" >&2; return 1; }
		# A short path: gamescope's Wayland socket path must fit in 108 bytes.
		rw_gamescope_runtime=$(mktemp -d "${TMPDIR:-/tmp}/rw-gamescope.XXXXXX")
		gameenv+=(SDL_AUDIODRIVER=dummy)
		rw_inside=(env XDG_RUNTIME_DIR="$rw_gamescope_runtime" gamescope --backend headless
			-W 1280 -H 720 -w 1280 -h 720 -- sh -c 'exec env -i DISPLAY="$DISPLAY" "$@"' sh)
		;;
	xvfb)
		local n
		for n in $(seq 90 199); do
			[ -e "/tmp/.X11-unix/X$n" ] || [ -e "/tmp/.X$n-lock" ] || break
		done
		nice -n 19 Xvfb ":$n" -screen 0 1280x720x24 -nolisten tcp > "$run/xvfb.log" 2>&1 &
		rw_xvfb_pid=$!
		sleep 2
		kill -0 "$rw_xvfb_pid" || { echo "Xvfb :$n failed" >&2; return 1; }
		gameenv+=(DISPLAY=":$n" LIBGL_ALWAYS_SOFTWARE=1 SDL_AUDIODRIVER=dummy)
		;;
	screen)
		[ -n "${DISPLAY:-}" ] || { echo "DISPLAY is not set" >&2; return 1; }
		gameenv+=(DISPLAY="$DISPLAY" XDG_RUNTIME_DIR="${XDG_RUNTIME_DIR:-}")
		[ -n "${XDG_SESSION_TYPE:-}" ] && gameenv+=(XDG_SESSION_TYPE="$XDG_SESSION_TYPE")
		[ -n "${XAUTHORITY:-}" ] && gameenv+=(XAUTHORITY="$XAUTHORITY")
		[ -n "${WAYLAND_DISPLAY:-}" ] && gameenv+=(WAYLAND_DISPLAY="$WAYLAND_DISPLAY")
		;;
	*)
		echo "unknown display mode $mode" >&2
		return 1
		;;
	esac
	local wrap=()
	[ "$timeout" -gt 0 ] && wrap=(timeout -k 30 "$timeout")
	# gamescope: the game's env -i runs inside it (the sh above), so it is not repeated here.
	local launcher=(env -i)
	[ "$mode" = gamescope ] && launcher=("${rw_inside[@]}")

	local before after status=0 pid unit
	rw_steam_ok=0
	before=$(rw_steam_lines)
	# A named scope: when the game restarts itself (after the mod list changes), it starts
	# its replacement and exits, and the replacement stays in this scope.
	unit="rimworld-$$-$RANDOM"
	(cd "$copy" && exec systemd-run --user --scope -q --unit="$unit" -p MemoryMax="$RW_MEMORY_MAX" -- \
		nice -n 19 "${launcher[@]}" "${gameenv[@]}" "${wrap[@]}" "$exe" "${args[@]}") \
		> "$run/stdout.txt" 2>&1 &
	pid=$!
	echo "game pid $pid, output in $run"
	wait "$pid" || status=$?
	if systemctl --user is-active --quiet "$unit.scope"; then
		echo "the game restarted itself; waiting for the replacement to exit"
		while systemctl --user is-active --quiet "$unit.scope"; do sleep 2; done
		status=0
	fi
	after=$(rw_steam_lines)

	if [ -n "$rw_xvfb_pid" ]; then kill "$rw_xvfb_pid" 2>/dev/null || true; rw_xvfb_pid=; fi
	find "$run/home" -name Player.log -exec cp {} "$run/Player.log" \;

	if [ "$after" -gt "$before" ] && tail -n "$((after - before))" "$RW_STEAM_LOG" | grep -q 'AppID 294100 adding PID'; then
		echo "FAIL Steam tracked the game:" >&2
		tail -n "$((after - before))" "$RW_STEAM_LOG" | grep 'AppID 294100 adding PID' >&2
		return 1
	fi
	rw_steam_ok=1
	echo "Steam: no new lines for app 294100"
	[ "$status" -eq 124 ] && echo "game timed out after ${timeout}s"
	return "$status"
}
