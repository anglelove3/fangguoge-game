extends SceneTree

func _init() -> void:
	call_deferred("_run")


func _run() -> void:
	await process_frame
	await process_frame
	DirAccess.make_dir_recursive_absolute("/opt/cursor/artifacts")
	await _shot_ride("morning", false, false, "module5_ride_morning.png")
	await _shot_ride("rain", true, false, "module5_ride_rain.png")
	await _shot_ride("dusk", false, true, "module5_ride_dusk_push.png")
	await _shot_menu_ui()
	quit()


func _snap(name: String) -> void:
	await process_frame
	await process_frame
	await process_frame
	var img := root.get_viewport().get_texture().get_image()
	if img:
		img.save_png("/opt/cursor/artifacts/" + name)
		print("SNAP ", name)


func _shot_ride(tint: String, rain: bool, push: bool, file: String) -> void:
	var ride = load("res://scripts/ui/RideTrack.cs").new()
	root.add_child(ride)
	ride.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	ride.call("EnableRideGameplay")
	ride.call("SetTint", tint)
	ride.call("SetRain", rain, 0.05)
	ride.call("SetBattery", 64.0 if not push else 8.0, "")
	ride.call("Start", -14.0)
	if push:
		ride.call("SetDuskDrain", true)
		ride.call("BeginPushFinale")
	ride.call("SetObjective", "向南 · 水彩公路")
	for i in 28:
		await process_frame
	await _snap(file)
	ride.queue_free()
	await process_frame
	await process_frame


func _shot_menu_ui() -> void:
	var menu_scene = load("res://scenes/main_menu/main_menu.tscn")
	var menu = menu_scene.instantiate()
	root.add_child(menu)
	for i in 12:
		await process_frame
	menu.call("OpenStoryTree")
	for i in 10:
		await process_frame
	await _snap("module5_story_tree.png")
	var tree = menu.get_node_or_null("StoryTreeLayer")
	if tree:
		tree.queue_free()
	await process_frame
	menu.call("OpenAchievements")
	for i in 10:
		await process_frame
	await _snap("module5_achievements.png")
	var ach = menu.get_node_or_null("AchievementsLayer")
	if ach:
		ach.queue_free()
	await process_frame
	menu.call("OpenMemoryGallery")
	for i in 10:
		await process_frame
	await _snap("module5_memory_gallery.png")
	menu.queue_free()
	await process_frame

	var settings_scene = load("res://scenes/ui/settings/settings.tscn")
	var settings = settings_scene.instantiate()
	root.add_child(settings)
	for i in 12:
		await process_frame
	await _snap("module5_settings.png")
	var scroll := _find_scroll(settings)
	if scroll:
		scroll.scroll_vertical = 420
		for i in 6:
			await process_frame
		await _snap("module5_settings_display.png")
	settings.queue_free()


func _find_scroll(n: Node) -> ScrollContainer:
	if n is ScrollContainer:
		return n
	for c in n.get_children():
		var found := _find_scroll(c)
		if found:
			return found
	return null
