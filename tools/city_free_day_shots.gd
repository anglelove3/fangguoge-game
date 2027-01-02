extends SceneTree

func _init() -> void:
	call_deferred("_run")


func _run() -> void:
	await process_frame
	await process_frame
	DirAccess.make_dir_recursive_absolute("/opt/cursor/artifacts")

	var overlay = load("res://scripts/ui/CityMapFreeDayOverlay.cs").new()
	root.add_child(overlay)
	overlay.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	for i in 12:
		await process_frame

	overlay.call("DebugReset")
	overlay.call("DebugSetSlot", "evening")
	for i in 8:
		await process_frame
	await _snap("city_free_day_map.png")

	overlay.call("DebugOpenLocation", "bar")
	for i in 8:
		await process_frame
	await _snap("city_free_day_event.png")

	overlay.call("DebugReset")
	overlay.call("DebugOpenLocation", "dorm")
	for i in 3:
		await process_frame
	overlay.call("DebugChooseFirstAvailable")
	for i in 3:
		await process_frame
	overlay.call("DebugDismissCard")
	overlay.call("DebugOpenLocation", "bar")
	for i in 3:
		await process_frame
	overlay.call("DebugChooseFirstAvailable")
	for i in 3:
		await process_frame
	overlay.call("DebugDismissCard")
	overlay.call("DebugOpenLocation", "dorm")
	for i in 3:
		await process_frame
	overlay.call("DebugChooseFirstAvailable")
	for i in 3:
		await process_frame
	overlay.call("DebugShowDiary")
	for i in 8:
		await process_frame
	await _snap("city_free_day_diary.png")

	print("SHOTS_DONE")
	quit()


func _snap(name: String) -> void:
	await process_frame
	await process_frame
	await process_frame
	var img := root.get_viewport().get_texture().get_image()
	if img:
		img.save_png("/opt/cursor/artifacts/" + name)
		print("SNAP ", name, " ", img.get_width(), "x", img.get_height())
	else:
		print("SNAP_FAIL ", name)
