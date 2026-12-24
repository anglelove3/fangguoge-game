extends SceneTree

func _init() -> void:
	call_deferred("_run")


func _run() -> void:
	await process_frame
	DirAccess.make_dir_recursive_absolute("/opt/cursor/artifacts")
	await _shot_ride()
	await _shot_billiard()
	await _shot_bar()
	await _shot_letter()
	quit()


func _snap(name: String) -> void:
	await process_frame
	await process_frame
	var img := root.get_viewport().get_texture().get_image()
	if img:
		img.save_png("/opt/cursor/artifacts/" + name)


func _shot_ride() -> void:
	var ride = load("res://scripts/ui/RideTrack.cs").new()
	root.add_child(ride)
	ride.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	var tex = load("res://assets/art/backgrounds/ch12_road_v3.jpg")
	if tex:
		ride.call("SetBackground", tex)
	ride.call("EnableRideGameplay")
	ride.call("SetTint", "rain")
	ride.call("SetRain", true, 0.05)
	ride.call("SetBattery", 64.0, "")
	ride.call("Start", -14.0)
	ride.call("SetObjective", "雨段 · 躲开水洼，电量自己往下走")
	for i in 20:
		await process_frame
	await _snap("module3_ride_rain.png")
	ride.call("SetDuskDrain", true)
	ride.call("BeginPushFinale")
	for i in 8:
		await process_frame
	await _snap("module3_ride_push.png")
	ride.queue_free()
	await process_frame


func _shot_billiard() -> void:
	var game = load("res://scripts/ui/billiard/BilliardGame.cs").new()
	root.add_child(game)
	game.set("Mode", 0)
	game.call("Open")
	for i in 16:
		await process_frame
	await _snap("module3_billiard_story.png")
	game.queue_free()
	await process_frame


func _shot_bar() -> void:
	var sing = load("res://scripts/ui/minigames/BarSingGame.cs").new()
	root.add_child(sing)
	sing.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	for i in 18:
		await process_frame
	await _snap("module3_bar_sing.png")
	sing.queue_free()
	await process_frame


func _shot_letter() -> void:
	var rain = load("res://scripts/ui/minigames/RainLetterGame.cs").new()
	root.add_child(rain)
	rain.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	for i in 12:
		await process_frame
	await _snap("module3_rain_letter.png")
	rain.queue_free()
