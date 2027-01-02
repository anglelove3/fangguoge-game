extends SceneTree

func _init() -> void:
	call_deferred("_run")


func _run() -> void:
	await process_frame
	await process_frame
	DirAccess.make_dir_recursive_absolute("/opt/cursor/artifacts")
	var qa = load("res://scripts/ui/ModuleQaHost.cs").new()
	root.add_child(qa)
	qa.call("SeedNarrative")

	var host := Control.new()
	host.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	root.add_child(host)

	qa.call("ShowRemembers", host)
	for i in 12:
		await process_frame
	await _click_named(host, "她那边")
	for i in 8:
		await process_frame
	await _click_named(host, "收杆之后")
	for i in 8:
		await process_frame
	await _snap("01_her_perspective.png")
	_clear(host)

	qa.call("ShowNotes", host)
	for i in 10:
		await process_frame
	await _click_named(host, "未发送草稿箱")
	for i in 8:
		await process_frame
	await _snap("02_unsent_drafts.png")
	_clear(host)

	var overlay_packed = load("res://scenes/ui/chat/chat_overlay.tscn")
	var overlay = overlay_packed.instantiate()
	root.add_child(overlay)
	overlay.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	if overlay.has_method("Open"):
		overlay.call("Open", "ch09_jie")
	for i in 20:
		await process_frame
	await _snap("03_wechat_reply_timing.png")
	overlay.queue_free()
	await process_frame

	qa.call("OpenDesk", host)
	for i in 12:
		await process_frame
	await _click_named(root, "拼贴：选两件并排")
	for i in 4:
		await process_frame
	await _click_named(root, "去南昌的车票")
	for i in 3:
		await process_frame
	await _click_named(root, "一对贝壳")
	for i in 8:
		await process_frame
	await _snap("04_desk_collage.png")
	quit()


func _snap(name: String) -> void:
	await process_frame
	await process_frame
	await process_frame
	var img := root.get_viewport().get_texture().get_image()
	if img:
		img.save_png("/opt/cursor/artifacts/" + name)
		print("SNAP ", name)


func _clear(host: Control) -> void:
	for c in host.get_children():
		c.queue_free()
	await process_frame


func _click_named(n: Node, text: String) -> void:
	var btn := _find_button(n, text)
	if btn:
		btn.emit_signal("pressed")
		print("CLICK ", text)
	else:
		print("MISS ", text)
	await process_frame


func _find_button(n: Node, text: String) -> Button:
	if n is Button and (n as Button).text.find(text) >= 0:
		return n
	if n is Button:
		var nested := _find_label_text(n, text)
		if nested:
			return n
	for c in n.get_children():
		var found := _find_button(c, text)
		if found:
			return found
	return null


func _find_label_text(n: Node, text: String) -> bool:
	if n is Label and (n as Label).text.find(text) >= 0:
		return true
	for c in n.get_children():
		if _find_label_text(c, text):
			return true
	return false
