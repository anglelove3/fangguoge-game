extends SceneTree

func _init() -> void:
	call_deferred("_run")


func _run() -> void:
	await process_frame
	await process_frame
	DirAccess.make_dir_recursive_absolute("/opt/cursor/artifacts")
	var gm = root.get_node_or_null("/root/GameManager")
	if gm:
		if gm.has_method("MarkProgress"):
			gm.call("MarkProgress", 16)
		if gm.has_method("RecordChoice"):
			gm.call("RecordChoice", "ch12_gate_eve", 0)
			gm.call("RecordChoice", "ch11_gate_lab", 0)
			gm.call("RecordChoice", "ch11_gate_night2", 0)
	await _shot_album()
	await _shot_chat_voice()
	await _shot_chat_recall()
	quit()


func _snap(name: String) -> void:
	await process_frame
	await process_frame
	await process_frame
	var img := root.get_viewport().get_texture().get_image()
	if img:
		img.save_png("/opt/cursor/artifacts/" + name)
		print("SNAP ", name)


func _open_overlay():
	var packed = load("res://scenes/ui/chat/chat_overlay.tscn")
	var overlay = packed.instantiate()
	root.add_child(overlay)
	overlay.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	return overlay


func _shot_album() -> void:
	var overlay = _open_overlay()
	if overlay.has_method("OpenPhoneApp"):
		overlay.call("OpenPhoneApp", "album")
	for i in 24:
		await process_frame
	await _snap("module4_album.png")
	overlay.queue_free()
	await process_frame


func _shot_chat_voice() -> void:
	var overlay = _open_overlay()
	if overlay.has_method("Open"):
		overlay.call("Open", "ch12_jie")
	for i in 40:
		await process_frame
	await _snap("module4_wechat_voice.png")
	overlay.queue_free()
	await process_frame


func _shot_chat_recall() -> void:
	var overlay = _open_overlay()
	if overlay.has_method("Open"):
		overlay.call("Open", "ch11_jie")
	for i in 50:
		await process_frame
	await _snap("module4_wechat_recall.png")
	overlay.queue_free()
