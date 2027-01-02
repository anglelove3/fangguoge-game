extends SceneTree

var _fails: PackedStringArray = []
var _notes: PackedStringArray = []


func _init() -> void:
	call_deferred("_run")


func _run() -> void:
	await process_frame
	await process_frame
	DirAccess.make_dir_recursive_absolute("/opt/cursor/artifacts")

	var data_ok := FileAccess.file_exists("res://data/world/city_free_day.json")
	if data_ok:
		_ok("city_free_day.json present")
	else:
		_fail("missing city_free_day.json")

	var overlay = load("res://scripts/ui/CityMapFreeDayOverlay.cs").new()
	root.add_child(overlay)
	overlay.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	for i in 8:
		await process_frame

	if overlay.call("DebugSlot") != "morning" and overlay.call("DebugSlot") != "evening" and overlay.call("DebugSlot") != "night":
		_fail("slot missing after open")
	else:
		_ok("map opened, slot=" + str(overlay.call("DebugSlot")))

	overlay.call("DebugSetSlot", "evening")
	await process_frame
	if str(overlay.call("DebugSlot")) != "evening":
		_fail("failed to set evening")
	else:
		_ok("slot set to evening")

	overlay.call("DebugOpenLocation", "bar")
	for i in 4:
		await process_frame
	if not overlay.call("DebugHasEventCard"):
		_fail("bar event card did not open")
	else:
		_ok("bar event card opened")

	overlay.call("DebugChooseFirstAvailable")
	for i in 4:
		await process_frame
	_ok("choice resolved, slot now " + str(overlay.call("DebugSlot")))

	overlay.call("DebugShowDiary")
	for i in 4:
		await process_frame
	if not overlay.call("DebugHasDiary"):
		_fail("diary did not render")
	else:
		_ok("end-of-day diary rendered")

	var gm = root.get_node_or_null("/root/GameManager")
	if gm and gm.has_method("SaveGame"):
		gm.call("SaveGame")
	var save_path := ProjectSettings.globalize_path("user://savegame.json")
	if FileAccess.file_exists("user://savegame.json"):
		var txt := FileAccess.get_file_as_string("user://savegame.json")
		if txt.find("cityFreeDay") >= 0:
			_ok("cityFreeDay persisted in save")
		else:
			_fail("save missing cityFreeDay")
		var out := FileAccess.open("/opt/cursor/artifacts/city_free_day_save_snip.json", FileAccess.WRITE)
		if out:
			out.store_string(txt.substr(maxi(0, txt.find("cityFreeDay") - 20), 800))
	else:
		_fail("savegame.json missing after SaveGame path=" + save_path)

	var report := {"ok": _fails.is_empty(), "fails": _fails, "notes": _notes}
	var f := FileAccess.open("/opt/cursor/artifacts/city_free_day_qa.json", FileAccess.WRITE)
	if f:
		f.store_string(JSON.stringify(report, "\t"))
	print(JSON.stringify(report, "\t"))
	quit(0 if _fails.is_empty() else 1)


func _fail(msg: String) -> void:
	_fails.append(msg)
	print("FAIL ", msg)


func _ok(msg: String) -> void:
	_notes.append(msg)
	print("OK   ", msg)
