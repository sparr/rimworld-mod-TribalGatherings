# Sourced by play.sh and test.sh. tg_build builds the mod (to Source/TribalGatherings/bin/, not
# the committed release DLLs) and stages it as a mod folder at $TG_BUILD.
TG_BUILD=$ROOT/Tests/out/build

tg_build() {
	nice -n 19 dotnet build -c Release -v quiet -nologo -p:RIMWORLD_WORKSHOP="${RIMWORLD_WORKSHOP:?set RIMWORLD_WORKSHOP in local.env}" \
		"$ROOT/Source/TribalGatherings/TribalGatherings.csproj"
	rm -rf "$TG_BUILD"
	mkdir -p "$TG_BUILD"
	cp -r "$ROOT/About" "$ROOT/Common" "$ROOT/Languages" "$ROOT/LoadFolders.xml" "$TG_BUILD/"
	local v
	for v in 1.6 1.7; do
		mkdir -p "$TG_BUILD/$v/Assemblies"
		cp "$ROOT/Source/TribalGatherings/bin/$v/TribalGatherings.dll" "$TG_BUILD/$v/Assemblies/"
	done
}
