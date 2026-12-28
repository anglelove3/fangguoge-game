extends SceneTree

var _fails: PackedStringArray = []
var _notes: PackedStringArray = []


func _init() -> void:
	call_deferred("_run")


func _run() -> void:
	await process_frame
	await process_frame
	_check_assets()
	_check_ride()
	_check_audio()
	var report := {
		"ok": _fails.is_empty(),
		"fails": _fails,
		"notes": _notes,
	}
	DirAccess.make_dir_recursive_absolute("/opt/cursor/artifacts")
	var f := FileAccess.open("/opt/cursor/artifacts/module5_runtime.json", FileAccess.WRITE)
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


func _check_assets() -> void:
	for p in [
		"res://assets/ride/ride_bg_morning.jpg",
		"res://assets/ride/ride_bg_rain.jpg",
		"res://assets/ride/ride_bg_dusk.jpg",
		"res://assets/art/phone/wall_dorm_watercolor.jpg",
		"res://assets/audio/sfx/sfx_water_skip.ogg",
		"res://assets/audio/bgm/bgm_sun_theme_v1.mp3",
	]:
		if FileAccess.file_exists(p) or ResourceLoader.exists(p):
			_ok("asset " + p)
		else:
			_fail("missing " + p)


func _check_ride() -> void:
	var ride = load("res://scripts/ui/RideTrack.cs").new()
	root.add_child(ride)
	ride.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	ride.size = Vector2(1920, 1080)
	ride.call("EnableRideGameplay")
	if not ride.get("RideGameplayOn"):
		_fail("EnableRideGameplay did not stick")
	else:
		_ok("ride gameplay on")
	ride.call("SetBattery", 100.0, "满油出发")
	ride.call("Start", -14.0)
	ride.call("SetTint", "morning")
	if str(ride.get("CurrentMood")) != "morning":
		_fail("morning mood missing")
	else:
		_ok("mood morning")
	ride.call("SetTint", "rain")
	ride.call("SetRain", true, 0.05)
	if not ride.get("IsRaining"):
		_fail("rain flag missing")
	else:
		_ok("rain on")
	ride.call("NotifyObstacleHit", 0)
	var bat = float(ride.get("BatteryPercent"))
	if bat > 98.1:
		_fail("puddle hit did not drain 2%")
	else:
		_ok("puddle hit drain")
	ride.call("SetDuskDrain", true)
	ride.call("BeginPushFinale")
	if not ride.get("IsPushing"):
		_fail("push finale missing")
	else:
		_ok("push finale")
	ride.queue_free()


func _check_audio() -> void:
	if ResourceLoader.exists("res://assets/audio/sfx/sfx_water_skip.ogg"):
		_ok("water skip sfx")
	else:
		_fail("water skip sfx missing")
