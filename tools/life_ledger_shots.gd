extends SceneTree

func _init() -> void:
	call_deferred("_run")


func _run() -> void:
	await process_frame
	await process_frame
	DirAccess.make_dir_recursive_absolute("/opt/cursor/artifacts")
	var gm = root.get_node_or_null("/root/GameManager")
	if gm and gm.has_method("MarkProgress"):
		gm.call("MarkProgress", 16)
	var packed = load("res://scenes/ui/chat/chat_overlay.tscn")
	var overlay = packed.instantiate()
	root.add_child(overlay)
	overlay.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	if overlay.has_method("OpenPhoneApp"):
		overlay.call("OpenPhoneApp", "ledger")
	for i in 28:
		await process_frame
	await _snap("life_ledger_overview.png")

	var page = _find_ledger(overlay)
	if page and page.has_method("OpenReceiptById"):
		page.call("OpenReceiptById", "cocoa_ch02")
	for i in 16:
		await process_frame
	if page and page.has_method("StampOpenReceipt"):
		page.call("StampOpenReceipt", "当时好穷")
	for i in 16:
		await process_frame
	await _snap("life_ledger_receipt_tag.png")
	quit()


func _find_ledger(node: Node) -> Node:
	if node == null:
		return null
	if node.has_method("OpenReceiptById"):
		return node
	for child in node.get_children():
		var found = _find_ledger(child)
		if found:
			return found
	return null


func _snap(name: String) -> void:
	await process_frame
	await process_frame
	await process_frame
	var img := root.get_viewport().get_texture().get_image()
	if img:
		img.save_png("/opt/cursor/artifacts/" + name)
		print("SNAP ", name)
