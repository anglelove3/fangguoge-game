extends SceneTree

var _fails: PackedStringArray = []
var _notes: PackedStringArray = []


func _init() -> void:
	call_deferred("_run")


func _run() -> void:
	await process_frame
	await process_frame
	DirAccess.make_dir_recursive_absolute("/opt/cursor/artifacts")

	var gm = root.get_node_or_null("/root/GameManager")
	if gm and gm.has_method("HasSaveFile") and gm.call("HasSaveFile"):
		var loaded = gm.call("LoadGame")
		if loaded:
			_ok("old or current save loaded")
		else:
			_fail("save existed but LoadGame failed")
	else:
		_ok("no prior save, start clean")

	if FileAccess.file_exists("res://data/world/delayed_echoes.json"):
		_ok("delayed_echoes.json present")
	else:
		_fail("missing delayed_echoes.json")

	var overlay = load("res://scripts/ui/CityMapFreeDayOverlay.cs").new()
	root.add_child(overlay)
	overlay.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	for i in 8:
		await process_frame

	overlay.call("DebugReset")
	overlay.call("DebugAllowMoments")
	await process_frame

	overlay.call("DebugOpenMoment", "reconcile")
	for i in 8:
		await process_frame
	if not _moment_open():
		_fail("reconcile moment did not open")
	else:
		_ok("reconcile moment opened")
	overlay.call("DebugForceFinishMoment")
	for i in 6:
		await process_frame
	if _moment_open():
		_fail("reconcile moment did not resolve")
	else:
		_ok("reconcile moment resolved")

	overlay.call("DebugOpenMoment", "umbrella")
	for i in 8:
		await process_frame
	if not _moment_open():
		_fail("umbrella moment did not open")
	else:
		_ok("umbrella moment opened")
	overlay.call("DebugForceFinishMoment")
	for i in 6:
		await process_frame
	if _moment_open():
		_fail("umbrella moment did not resolve")
	else:
		_ok("umbrella moment resolved")

	overlay.call("DebugOpenMoment", "rewrite")
	for i in 8:
		await process_frame
	if not _moment_open():
		_fail("rewrite moment did not open")
	else:
		_ok("rewrite moment opened")
	overlay.call("DebugForceFinishMoment")
	for i in 6:
		await process_frame
	if _moment_open():
		_fail("rewrite moment did not resolve")
	else:
		_ok("rewrite moment resolved")

	overlay.call("DebugReset")
	overlay.call("DebugSkipMinigames")
	overlay.call("DebugSetSlot", "night")
	await process_frame
	var pending := str(overlay.call("DebugPendingDilemma"))
	if pending != "night_bar_or_rain":
		_fail("expected night_bar_or_rain, got " + pending)
	else:
		_ok("night dilemma pending")
	overlay.call("DebugShowDilemma")
	for i in 6:
		await process_frame
	if not overlay.call("DebugHasDilemma"):
		_fail("dilemma card did not render")
	else:
		_ok("dilemma card rendered")
	overlay.call("DebugResolveDilemma", false)
	for i in 6:
		await process_frame
	var follow := str(overlay.call("DebugFollowUp"))
	if follow.find("打车回宿舍") < 0:
		_fail("bar gig did not log restrained WeChat follow-up, got " + follow)
	else:
		_ok("restrained WeChat follow-up logged")
	overlay.call("DebugDismissCard")

	overlay.call("DebugReset")
	overlay.call("DebugGift", "rock_cassette")
	overlay.call("DebugBeginNextDay")
	await process_frame
	var bio := str(overlay.call("DebugBio"))
	if bio.find("旧一点") < 0:
		_fail("cassette gift did not change bio, got " + bio)
	else:
		_ok("delayed echo bio updated: " + bio)

	overlay.call("DebugSetSlot", "evening")
	overlay.call("DebugOpenLocation", "riverside")
	for i in 4:
		await process_frame
	overlay.call("DebugDismissCard")
	overlay.call("DebugOpenCouplePanel")
	for i in 6:
		await process_frame
	if not overlay.call("DebugHasCouplePanel"):
		_fail("couple diary did not render")
	else:
		_ok("couple diary rendered with delayed echoes")

	overlay.call("DebugReset")
	overlay.call("DebugSkipMinigames")
	overlay.call("DebugSetSlot", "evening")
	overlay.call("DebugOpenLocation", "riverside")
	for i in 4:
		await process_frame
	overlay.call("DebugChooseFirstAvailable")
	for i in 4:
		await process_frame
	var cue := str(overlay.call("DebugLivingCue"))
	if cue.find("+") >= 0 or cue.find("心动") >= 0:
		_fail("living feedback still looks mechanical: " + cue)
	elif cue.is_empty():
		_fail("living feedback empty")
	else:
		_ok("living feedback: " + cue)

	if gm and gm.has_method("SaveGame"):
		gm.call("SaveGame")
	if FileAccess.file_exists("user://savegame.json"):
		var txt := FileAccess.get_file_as_string("user://savegame.json")
		if txt.find("emotionalEchoes") >= 0:
			_ok("emotionalEchoes persisted")
		else:
			_fail("save missing emotionalEchoes")
		# 旧档兼容：去掉新字段再读
		var stripped := txt.replace("emotionalEchoes", "emotionalEchoes_old")
		var f := FileAccess.open("user://savegame.json", FileAccess.WRITE)
		if f:
			f.store_string(stripped)
			f.close()
		if gm.call("LoadGame"):
			_ok("old save without emotionalEchoes loaded")
		else:
			_fail("old save without emotionalEchoes failed to load")
	else:
		_fail("savegame.json missing")

	var report := {"ok": _fails.is_empty(), "fails": _fails, "notes": _notes}
	var out := FileAccess.open("/opt/cursor/artifacts/soul_polish_qa.json", FileAccess.WRITE)
	if out:
		out.store_string(JSON.stringify(report, "\t"))
	print(JSON.stringify(report, "\t"))
	quit(0 if _fails.is_empty() else 1)


func _moment_open() -> bool:
	return root.get_node_or_null("EmotionalMomentLayer") != null


func _fail(msg: String) -> void:
	_fails.append(msg)
	print("FAIL ", msg)


func _ok(msg: String) -> void:
	_notes.append(msg)
	print("OK   ", msg)
