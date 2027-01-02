extends SceneTree

var _fails: PackedStringArray = []


func _init() -> void:
	call_deferred("_run")


func _run() -> void:
	await process_frame
	await process_frame
	DirAccess.make_dir_recursive_absolute("/opt/cursor/artifacts")

	var gm = root.get_node_or_null("/root/GameManager")
	if gm and gm.has_method("HasSaveFile") and gm.call("HasSaveFile"):
		gm.call("LoadGame")
		print("OLD_SAVE_LOADED")
	else:
		print("NO_OLD_SAVE")

	var overlay = load("res://scripts/ui/CityMapFreeDayOverlay.cs").new()
	root.add_child(overlay)
	overlay.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	for i in 10:
		await process_frame
	overlay.call("DebugReset")
	overlay.call("DebugSkipMinigames")
	overlay.call("DebugSetSlot", "evening")
	for i in 6:
		await process_frame

	var bar = load("res://scripts/ui/minigames/BarRhythmMiniGame.cs").new()
	root.add_child(bar)
	bar.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	for i in 90:
		await process_frame
	await _snap("bar_rhythm_minigame.png")
	bar.call("DebugForceFinish", "完美演出")
	for i in 4:
		await process_frame
	bar.queue_free()

	overlay.call("DebugBarGig")
	for i in 4:
		await process_frame

	overlay.call("DebugOpenShop")
	for i in 8:
		await process_frame
	var shop = root.get_node_or_null("CityShopLayer")
	if shop:
		var panel = shop.get_child(0)
		panel.call("DebugBuyAndGift", "hot_cocoa")
		for i in 8:
			await process_frame
		await _snap("shop_gift_wanying.png")
		shop.queue_free()
	else:
		_fail("shop layer missing")

	var packed = load("res://scenes/ui/chat/chat_overlay.tscn")
	var phone = packed.instantiate()
	root.add_child(phone)
	phone.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	if phone.has_method("OpenPhoneApp"):
		phone.call("OpenPhoneApp", "ledger")
	for i in 24:
		await process_frame
	await _snap("ledger_live_sync.png")

	if _fails.is_empty():
		print("LIFE_RPG_QA_OK")
		quit()
	else:
		for f in _fails:
			print("FAIL ", f)
		quit(1)


func _snap(name: String) -> void:
	await process_frame
	await process_frame
	await process_frame
	var img := root.get_viewport().get_texture().get_image()
	if img:
		img.save_png("/opt/cursor/artifacts/" + name)
		print("SNAP ", name, " ", img.get_width(), "x", img.get_height())
	else:
		_fail("snap " + name)


func _fail(msg: String) -> void:
	_fails.append(msg)
	print("FAIL ", msg)
