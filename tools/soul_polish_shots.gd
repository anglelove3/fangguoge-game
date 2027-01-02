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
	for i in 10:
		await process_frame

	overlay.call("DebugReset")
	overlay.call("DebugAllowMoments")
	overlay.call("DebugOpenMoment", "reconcile")
	for i in 12:
		await process_frame
	await _snap("emotional_reconcile_puzzle.png")
	overlay.call("DebugForceFinishMoment")
	for i in 6:
		await process_frame

	overlay.call("DebugReset")
	overlay.call("DebugAllowMoments")
	overlay.call("DebugSetSlot", "night")
	overlay.call("DebugShowDilemma")
	for i in 10:
		await process_frame
	await _snap("bittersweet_dilemma.png")
	overlay.call("DebugDismissCard")

	if FileAccess.file_exists("user://savegame.json"):
		DirAccess.remove_absolute(ProjectSettings.globalize_path("user://savegame.json"))
	overlay.call("DebugReset")
	overlay.call("DebugGift", "rock_cassette")
	overlay.call("DebugGift", "hand_cream")
	overlay.call("DebugBeginNextDay")
	overlay.call("DebugOpenCouplePanel")
	for i in 10:
		await process_frame
	await _snap("delayed_echo_couple_diary.png")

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
