extends SceneTree

func _init() -> void:
	call_deferred("_run")


func _run() -> void:
	await process_frame
	await process_frame
	DirAccess.make_dir_recursive_absolute("/opt/cursor/artifacts")
	var qa = load("res://scripts/ui/ModuleQaHost.cs").new()
	root.add_child(qa)
	var gm = root.get_node_or_null("/root/GameManager")
	if gm and gm.has_method("MarkProgress"):
		gm.call("MarkProgress", 21)
	qa.call("EnsureWallet")
	qa.call("AddMoney", 800)
	qa.call("Buy", "wall_dorm")
	qa.call("EquipWallpaper", "wall_dorm")
	qa.call("Buy", "card_shop_thermos")
	qa.call("Buy", "desk_mug")
	if gm and gm.has_method("AddItem"):
		gm.call("AddItem", "lighter")
		gm.call("AddItem", "bar_setlist")
		gm.call("AddItem", "rain_letter")

	var menu = load("res://scenes/main_menu/main_menu.tscn").instantiate()
	root.add_child(menu)
	for i in 10:
		await process_frame

	qa.call("OpenShop", menu)
	for i in 12:
		await process_frame
	await _snap("qa_shop.png")
	_free_root("ShopLayer")

	qa.call("OpenDesk", menu)
	for i in 12:
		await process_frame
	await _snap("qa_desk.png")
	var desk = root.get_node_or_null("DeskLayer")
	if desk:
		var dscroll := _find_scroll(desk)
		if dscroll:
			dscroll.scroll_vertical = 800
			for i in 4:
				await process_frame
	await _snap("qa_desk_keepsakes.png")
	_free_root("DeskLayer")

	var overlay_packed = load("res://scenes/ui/chat/chat_overlay.tscn")
	var overlay = overlay_packed.instantiate()
	root.add_child(overlay)
	overlay.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	if overlay.has_method("Open"):
		overlay.call("Open", "")
	for i in 16:
		await process_frame
	await _snap("qa_phone_wallpaper.png")
	overlay.queue_free()
	await process_frame

	var cold = load("res://scripts/ui/ColdTable.cs").new()
	root.add_child(cold)
	cold.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	for i in 16:
		await process_frame
	await _snap("qa_cold_table.png")
	cold.queue_free()

	menu.call("OpenStoryTree")
	for i in 8:
		await process_frame
	var tree = menu.get_node_or_null("StoryTreeLayer")
	if tree:
		var scroll := _find_scroll(tree)
		if scroll:
			scroll.scroll_vertical = 800
			for i in 4:
				await process_frame
	await _snap("qa_story_tree_endings.png")
	if tree:
		tree.queue_free()

	menu.call("OpenAchievements")
	for i in 8:
		await process_frame
	var ach = menu.get_node_or_null("AchievementsLayer")
	if ach:
		var scroll2 := _find_scroll(ach)
		if scroll2:
			scroll2.scroll_vertical = 900
			for i in 4:
				await process_frame
	await _snap("qa_achievements_new.png")
	if ach:
		var scroll3 := _find_scroll(ach)
		if scroll3:
			scroll3.scroll_vertical = 4000
			for i in 4:
				await process_frame
	await _snap("qa_achievements_bottom.png")
	menu.queue_free()

	var settings = load("res://scenes/ui/settings/settings.tscn").instantiate()
	root.add_child(settings)
	for i in 40:
		await process_frame
	await _snap("qa_settings_preview.png")
	var sscroll := _find_scroll(settings)
	if sscroll:
		sscroll.scroll_vertical = 2000
		for i in 6:
			await process_frame
	await _snap("qa_settings_bottom.png")
	settings.queue_free()
	quit()


func _snap(name: String) -> void:
	await process_frame
	await process_frame
	await process_frame
	var img := root.get_viewport().get_texture().get_image()
	if img:
		img.save_png("/opt/cursor/artifacts/" + name)
		print("SNAP ", name)


func _free_root(name: String) -> void:
	var n = root.get_node_or_null(name)
	if n:
		n.queue_free()


func _find_scroll(n: Node) -> ScrollContainer:
	if n is ScrollContainer:
		return n
	for c in n.get_children():
		var found := _find_scroll(c)
		if found:
			return found
	return null
