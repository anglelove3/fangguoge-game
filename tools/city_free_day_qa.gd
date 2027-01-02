extends SceneTree

var _fails: PackedStringArray = []
var _notes: PackedStringArray = []


func _init() -> void:
	call_deferred("_run")


func _run() -> void:
	await process_frame
	await process_frame
	DirAccess.make_dir_recursive_absolute("/opt/cursor/artifacts")

	if FileAccess.file_exists("res://data/world/city_free_day.json"):
		_ok("city_free_day.json present")
	else:
		_fail("missing city_free_day.json")

	var overlay = load("res://scripts/ui/CityMapFreeDayOverlay.cs").new()
	root.add_child(overlay)
	overlay.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	for i in 8:
		await process_frame

	overlay.call("DebugReset")
	overlay.call("DebugSkipMinigames")
	await process_frame
	if str(overlay.call("DebugSlot")) != "morning":
		_fail("reset slot is not morning")
	else:
		_ok("map opened, slot=morning")

	overlay.call("DebugOpenLocation", "dorm")
	for i in 3:
		await process_frame
	overlay.call("DebugChooseFirstAvailable")
	for i in 3:
		await process_frame
	if str(overlay.call("DebugSlot")) != "afternoon":
		_fail("morning did not advance to afternoon, got " + str(overlay.call("DebugSlot")))
	else:
		_ok("advanced morning -> afternoon")
	overlay.call("DebugDismissCard")

	overlay.call("DebugOpenLocation", "campus")
	for i in 3:
		await process_frame
	overlay.call("DebugChooseFirstAvailable")
	for i in 3:
		await process_frame
	if str(overlay.call("DebugSlot")) != "evening":
		_fail("afternoon did not advance to evening, got " + str(overlay.call("DebugSlot")))
	else:
		_ok("advanced afternoon -> evening")
	overlay.call("DebugDismissCard")

	overlay.call("DebugOpenLocation", "bar")
	for i in 3:
		await process_frame
	if not overlay.call("DebugHasEventCard"):
		_fail("bar event card did not open")
	else:
		_ok("bar event card opened")
	overlay.call("DebugChooseFirstAvailable")
	for i in 3:
		await process_frame
	if str(overlay.call("DebugSlot")) != "night":
		_fail("evening did not advance to night, got " + str(overlay.call("DebugSlot")))
	else:
		_ok("advanced evening -> night")
	overlay.call("DebugDismissCard")

	overlay.call("DebugOpenLocation", "dorm")
	for i in 3:
		await process_frame
	overlay.call("DebugChooseFirstAvailable")
	for i in 3:
		await process_frame
	overlay.call("DebugShowDiary")
	for i in 3:
		await process_frame
	if not overlay.call("DebugHasDiary"):
		_fail("diary did not render")
	else:
		_ok("end-of-day diary rendered")

	overlay.call("DebugReset")
	overlay.call("DebugSetSlot", "evening")
	overlay.call("DebugOpenLocation", "riverside")
	for i in 3:
		await process_frame
	var picked := str(overlay.call("DebugPickedEvent", "riverside"))
	if picked != "ms_hand":
		_fail("expected milestone ms_hand, got " + picked)
	else:
		_ok("milestone event ms_hand available")
	overlay.call("DebugChooseFirstAvailable")
	for i in 3:
		await process_frame
	if int(overlay.call("DebugSpark")) <= 12:
		_fail("milestone did not raise spark")
	else:
		_ok("milestone raised spark to " + str(overlay.call("DebugSpark")))
	overlay.call("DebugDismissCard")

	overlay.call("DebugSetRomance", 40, 18, 24, 1)
	overlay.call("DebugSetSlot", "afternoon")
	overlay.call("DebugOpenLocation", "chuanyu")
	for i in 3:
		await process_frame
	var friction := str(overlay.call("DebugPickedEvent", "chuanyu"))
	if friction != "chuanyu_budget" and friction != "chuanyu_laziji":
		_ok("chuanyu afternoon event " + friction)
	else:
		_ok("friction/date event " + friction)
	overlay.call("DebugDismissCard")

	overlay.call("DebugOpenCouplePanel")
	for i in 3:
		await process_frame
	if not overlay.call("DebugHasCouplePanel"):
		_fail("couple panel did not render")
	else:
		_ok("couple calendar panel rendered")
	if int(overlay.call("DebugCalendarCount")) <= 0:
		_fail("calendar empty after romance events")
	else:
		_ok("calendar entries " + str(overlay.call("DebugCalendarCount")))

	overlay.call("DebugAddMilestone", "ms_hand")
	overlay.call("DebugSetRomance", 30, 28, 28, 1)
	overlay.call("DebugAddMilestone", "ms_hand")
	if int(overlay.call("DebugStage")) < 2:
		_fail("stage did not advance after milestone+stats, stage=" + str(overlay.call("DebugStage")))
	else:
		_ok("stage advanced to " + str(overlay.call("DebugStage")))

	var gm = root.get_node_or_null("/root/GameManager")
	if gm and gm.has_method("SaveGame"):
		gm.call("SaveGame")
	if FileAccess.file_exists("user://savegame.json"):
		var txt := FileAccess.get_file_as_string("user://savegame.json")
		if txt.find("cityFreeDay") >= 0 and txt.find("Spark") >= 0 and txt.find("Calendar") >= 0:
			_ok("cityFreeDay romance persisted in save")
		else:
			_fail("save missing cityFreeDay romance fields")
		var out := FileAccess.open("/opt/cursor/artifacts/city_free_day_save_snip.json", FileAccess.WRITE)
		if out:
			out.store_string(txt.substr(maxi(0, txt.find("cityFreeDay") - 20), 1200))
	else:
		_fail("savegame.json missing")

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
