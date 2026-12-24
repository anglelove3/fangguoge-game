extends SceneTree

## Headless runtime checks for Module 3: ride drain/hit/push, billiards defaults, both mini-games.

var _fails: PackedStringArray = []
var _notes: PackedStringArray = []


func _init() -> void:
	call_deferred("_run")


func _run() -> void:
	await process_frame
	await process_frame
	_check_json()
	_check_ride()
	if not _notes.has("ride drain") and not str(_notes).contains("ride drain"):
		_fail("ride checks did not complete")
	_check_billiard()
	_check_minigames()
	var report := {
		"ok": _fails.is_empty(),
		"fails": _fails,
		"notes": _notes,
	}
	DirAccess.make_dir_recursive_absolute("/opt/cursor/artifacts")
	var f := FileAccess.open("/opt/cursor/artifacts/module3_runtime.json", FileAccess.WRITE)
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


func _new_cs(path: String) -> Node:
	var script = load(path)
	if script == null:
		_fail("cannot load " + path)
		return null
	var node = script.new()
	if node == null:
		_fail("cannot instantiate " + path)
	return node


func _check_json() -> void:
	for p in [
		"res://data/minigames/bar_sing.json",
		"res://data/minigames/rain_letter.json",
		"res://data/billiard/billiard.json",
	]:
		if not FileAccess.file_exists(p):
			_fail("missing " + p)
			continue
		var parsed = JSON.parse_string(FileAccess.get_file_as_string(p))
		if parsed == null:
			_fail("bad json " + p)
		else:
			_ok("json " + p)
	var bill = JSON.parse_string(FileAccess.get_file_as_string("res://data/billiard/billiard.json"))
	if typeof(bill) == TYPE_DICTIONARY:
		var comments = bill.get("comments", {})
		for key in ["story_win", "story_lose", "story_resign"]:
			if not comments.has(key) or comments[key].size() < 3:
				_fail("billiard missing authored " + key)
			else:
				_ok("billiard " + key)
	var bar = JSON.parse_string(FileAccess.get_file_as_string("res://data/minigames/bar_sing.json"))
	if typeof(bar) != TYPE_DICTIONARY or bar.get("charts", []).size() < 1:
		_fail("bar charts missing")
	else:
		_ok("bar charts %s" % bar.get("charts", []).size())
	var letter = JSON.parse_string(FileAccess.get_file_as_string("res://data/minigames/rain_letter.json"))
	if typeof(letter) != TYPE_DICTIONARY or letter.get("prompts", []).size() < 3:
		_fail("letter prompts missing")
	else:
		_ok("letter prompts %s" % letter.get("prompts", []).size())


func _check_ride() -> void:
	var ride = _new_cs("res://scripts/ui/RideTrack.cs")
	if ride == null:
		return
	root.add_child(ride)
	ride.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	ride.size = Vector2(1920, 1080)
	ride.visible = true
	if not ride.has_method("EnableRideGameplay") and not ride.has_method("enable_ride_gameplay"):
		_fail("RideTrack missing EnableRideGameplay")
		ride.queue_free()
		return
	if ride.has_method("EnableRideGameplay"):
		ride.call("EnableRideGameplay")
	else:
		ride.call("enable_ride_gameplay")
	if not ride.get("RideGameplayOn"):
		_fail("EnableRideGameplay did not stick")
	ride.call("SetBattery", 100.0, "满电出门")
	ride.call("Start", -14.0)
	var start: float = ride.get("BatteryPercent")
	for i in 24:
		ride._Process(0.25)
	var after: float = ride.get("BatteryPercent")
	if after >= start - 0.4:
		_fail("ride battery did not drain: %s -> %s" % [start, after])
	else:
		_ok("ride drain %s -> %s" % [start, after])
	var before_hit: float = ride.get("BatteryPercent")
	ride.call("NotifyObstacleHit", 0)
	if float(ride.get("BatteryPercent")) > before_hit - 1.9:
		_fail("puddle hit did not cost ~2%%: %s -> %s" % [before_hit, ride.get("BatteryPercent")])
	else:
		_ok("puddle hit penalty")
	ride.call("SetRain", true, 0.01)
	if not ride.get("IsRaining"):
		_fail("rain flag")
	else:
		_ok("rain on")
	ride.call("SetDuskDrain", true)
	ride.call("SetBattery", 1.0, "")
	for i in 6:
		ride._Process(0.2)
	ride.call("NotifyObstacleHit", 1)
	if not ride.get("IsPushing"):
		_fail("dusk dry did not enter push finale")
	else:
		_ok("push finale")
	ride.call("Stop", 1.4)
	ride.queue_free()


func _check_billiard() -> void:
	var game = _new_cs("res://scripts/ui/billiard/BilliardGame.cs")
	if game == null:
		return
	root.add_child(game)
	if int(game.get("AiTier")) != 0:
		_fail("story default AI is not Casual: %s" % game.get("AiTier"))
	else:
		_ok("billiard default Casual")
	game.set("Mode", 0)
	game.call("Open")
	if int(game.get("AiTier")) != 0:
		_fail("story Open did not keep Casual")
	else:
		_ok("story Open Casual")
	game.queue_free()


func _check_minigames() -> void:
	var sing = _new_cs("res://scripts/ui/minigames/BarSingGame.cs")
	if sing:
		root.add_child(sing)
		sing.size = Vector2(1920, 1080)
		_ok("barsing instantiated")
		sing.queue_free()
	var rain = _new_cs("res://scripts/ui/minigames/RainLetterGame.cs")
	if rain:
		root.add_child(rain)
		rain.size = Vector2(1920, 1080)
		_ok("rainletter instantiated")
		rain.queue_free()
