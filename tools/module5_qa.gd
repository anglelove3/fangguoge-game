extends SceneTree

var _fails: PackedStringArray = []
var _notes: PackedStringArray = []
var qa


func _init() -> void:
	call_deferred("_run")


func _run() -> void:
	await process_frame
	await process_frame
	qa = load("res://scripts/ui/ModuleQaHost.cs").new()
	root.add_child(qa)
	_check_input()
	_check_shop_cold()
	_check_wallpaper()
	_check_desk()
	_check_ride_restore()
	_check_endings()
	_check_hubs()
	await _check_save_load()
	var report := {"ok": _fails.is_empty(), "fails": _fails, "notes": _notes}
	DirAccess.make_dir_recursive_absolute("/opt/cursor/artifacts")
	var f := FileAccess.open("/opt/cursor/artifacts/module5_qa.json", FileAccess.WRITE)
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


func _check_input() -> void:
	for action in ["ui_accept", "ui_cancel", "ui_left", "ui_right", "ride_left", "ride_right", "game_menu"]:
		if InputMap.has_action(action):
			_ok("input " + action)
		else:
			_fail("missing input " + action)


func _check_shop_cold() -> void:
	var gm = root.get_node_or_null("/root/GameManager")
	if gm and gm.has_method("MarkProgress"):
		gm.call("MarkProgress", 21)
	qa.call("EnsureWallet")
	qa.call("AddMoney", 400)
	var msg = str(qa.call("Buy", "card_shop_thermos"))
	if not qa.call("Owns", "card_shop_thermos"):
		_fail("shop card buy failed: " + msg)
		return
	_ok("bought shop_thermos")
	if not qa.call("CatalogHas", "shop_thermos"):
		_fail("ColdTable catalog missing shop_thermos")
	else:
		_ok("ColdTable catalog has shop_thermos")
	if not qa.call("CardUnlocked", "shop_thermos"):
		_fail("shop_thermos not unlocked for ColdTable")
	else:
		_ok("shop_thermos unlocked")
	var cold = load("res://scripts/ui/ColdTable.cs").new()
	root.add_child(cold)
	cold.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	_ok("ColdTable instantiated with shop card owned")
	cold.queue_free()


func _check_wallpaper() -> void:
	qa.call("AddMoney", 200)
	var msg = str(qa.call("Buy", "wall_dorm"))
	if not qa.call("Owns", "wall_dorm"):
		_fail("wallpaper buy failed: " + msg)
		return
	qa.call("EquipWallpaper", "wall_dorm")
	var path = str(qa.call("CurrentWallpaper"))
	if path != "res://assets/art/phone/wall_dorm_watercolor.jpg":
		_fail("wallpaper path " + path)
	elif not ResourceLoader.exists(path):
		_fail("wallpaper texture missing")
	else:
		_ok("watercolor wallpaper equipped")


func _check_desk() -> void:
	var gm = root.get_node_or_null("/root/GameManager")
	if gm and gm.has_method("AddItem"):
		gm.call("AddItem", "lighter")
		gm.call("AddItem", "bar_setlist")
		gm.call("AddItem", "rain_letter")
	qa.call("AddMoney", 80)
	qa.call("Buy", "desk_mug")
	for id in ["bar_setlist", "rain_letter"]:
		if not qa.call("DeskHas", id):
			_fail("desk.json missing " + id)
		else:
			_ok("desk catalog " + id)
	if gm and gm.has_method("HasItem"):
		if gm.call("HasItem", "bar_setlist") and gm.call("HasItem", "rain_letter") and gm.call("HasItem", "lighter"):
			_ok("desk items granted")
		else:
			_fail("desk items not in inventory")


func _check_ride_restore() -> void:
	var ride = load("res://scripts/ui/RideTrack.cs").new()
	root.add_child(ride)
	ride.call("EnableRideGameplay")
	ride.call("SetBattery", 18.0, "")
	ride.call("SetDuskDrain", true)
	ride.call("BeginPushFinale")
	if abs(float(ride.get("BatteryPercent"))) > 0.1:
		_fail("push restore battery not zero")
	elif not ride.get("IsPushing"):
		_fail("push state lost")
	else:
		_ok("ride battery/push state")
	ride.call("SetBattery", 42.0, "")
	if ride.get("IsPushing"):
		_fail("SetBattery did not clear push")
	elif abs(float(ride.get("BatteryPercent")) - 42.0) > 0.1:
		_fail("battery restore mismatch")
	else:
		_ok("ride battery restore clears push")
	ride.queue_free()


func _check_endings() -> void:
	for key in ["sunny", "south", "hermit", "hidden"]:
		var path = "res://data/dialogues/endings/ch17_%s.json" % key
		var parsed = JSON.parse_string(FileAccess.get_file_as_string(path))
		if typeof(parsed) != TYPE_DICTIONARY:
			_fail("ending json " + key)
			continue
		var seq = parsed.get("sequences", {})
		var need = ["finale_%s_open" % key, "finale_%s_close" % key, "card_%s" % key]
		var missing := false
		for n in need:
			if not seq.has(n):
				_fail("ending missing " + n)
				missing = true
		if not missing:
			_ok("ending sequences " + key)


func _check_hubs() -> void:
	if int(qa.call("JukeboxTracks")) != 9:
		_fail("jukebox track count")
	else:
		_ok("jukebox 9 tracks")
	if int(qa.call("AchievementCount")) < 30:
		_fail("achievement count too small")
	else:
		_ok("achievements " + str(qa.call("AchievementCount")))
	var menu = load("res://scenes/main_menu/main_menu.tscn").instantiate()
	root.add_child(menu)
	menu.call("OpenStoryTree")
	if menu.get_node_or_null("StoryTreeLayer") == null:
		_fail("story tree did not open")
	else:
		_ok("story tree open")
	menu.call("OpenMemoryGallery")
	if menu.get_node_or_null("MemoryGalleryLayer") == null:
		_fail("memory gallery did not open")
	else:
		_ok("memory gallery open")
	menu.call("OpenAchievements")
	if menu.get_node_or_null("AchievementsLayer") == null:
		_fail("achievements did not open")
	else:
		_ok("achievements open")
	var gs = root.get_node_or_null("/root/GameSettings")
	if gs:
		gs.set("WindowWidth", 1600)
		gs.set("WindowHeight", 900)
		gs.set("Fullscreen", false)
		if gs.has_method("ApplyWindowMode"):
			gs.call("ApplyWindowMode")
		_ok("resolution apply")
	menu.queue_free()


func _check_save_load() -> void:
	var flags := {"whyIndex": 0, "packed": 2, "chargeIndex": 1, "shopMsgDone": 1, "rainIndex": 0, "battery": 0, "pushing": 1}
	if not qa.call("SaveThenPatchProgress", 12, 4, "", 0, flags):
		_fail("ch12 save patch/load failed")
		return
	var ch12 = load("res://scenes/chapters/ch12/ch12.tscn").instantiate()
	root.add_child(ch12)
	for i in 8:
		await process_frame
	var ride = _find_ride(ch12)
	if ride == null:
		_fail("ch12 resume missing RideTrack")
	elif abs(float(ride.get("BatteryPercent"))) > 0.6:
		_fail("ch12 resume battery " + str(ride.get("BatteryPercent")))
	elif not ride.get("IsPushing"):
		_fail("ch12 resume lost pushing")
	else:
		_ok("ch12 resume battery+push")
	ch12.queue_free()
	await process_frame
	await process_frame

	qa.call("SeedCh17Seen")
	# 默认好感/勇气 50 走南风。终章读档必须停在存档那一行，不能重头播或直接跳去结算。
	var seq := "finale_south_open"
	if not qa.call("SaveThenPatchProgress", 17, 0, seq, 3, {"scene": 1}):
		_fail("ch17 save patch/load south")
	else:
		var ch17 = load("res://scenes/chapters/ch17/ch17.tscn").instantiate()
		root.add_child(ch17)
		await process_frame
		if str(qa.call("SavedSequence")) != seq or int(qa.call("SavedLine")) != 3:
			_fail("ch17 ready save wiped resume point: %s #%s" % [qa.call("SavedSequence"), qa.call("SavedLine")])
		for i in 8:
			await process_frame
		var got_seq = str(qa.call("ResumeSequence"))
		var got_line = int(qa.call("ResumeLine"))
		if got_seq != seq:
			_fail("ch17 south resumed %s" % got_seq)
		elif got_line < 3:
			_fail("ch17 south line replayed from %s" % got_line)
		else:
			_ok("ch17 south resume line %s" % got_line)
		ch17.queue_free()
		await process_frame
		await process_frame
		var dm = root.get_node_or_null("/root/DialogueManager")
		if dm and dm.has_method("Stop"):
			dm.call("Stop")

	for key in ["sunny", "hermit", "hidden"]:
		var other = "finale_%s_open" % key
		if not qa.call("EndingSequenceLoaded", other):
			_fail("ending sequence not merged " + other)
		else:
			_ok("ending sequence merged " + other)
		if dm_stop():
			pass


func dm_stop() -> bool:
	var dm = root.get_node_or_null("/root/DialogueManager")
	if dm and dm.has_method("Stop"):
		dm.call("Stop")
	return true


func _find_ride(n: Node):
	if n.get_script() and str(n.get_script().resource_path).ends_with("RideTrack.cs"):
		return n
	for c in n.get_children():
		var found = _find_ride(c)
		if found:
			return found
	return null
