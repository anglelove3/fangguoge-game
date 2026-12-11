extends SceneTree

func _init() -> void:
	if not ClassDB.class_exists("GDCubismUserModel"):
		push_error("GDCubismUserModel missing")
		quit(1)
		return
	var model: Node2D = ClassDB.instantiate("GDCubismUserModel")
	root.add_child(model)
	model.set("assets", "res://assets/live2d/haru/Haru.model3.json")
	var assets: String = str(model.get("assets"))
	print("[live2d_smoke] assets=", assets)
	if assets.is_empty():
		push_error("model assets empty after load")
		quit(2)
		return
	var exprs = model.call("get_expressions")
	print("[live2d_smoke] expressions=", exprs)
	var motions = model.call("get_motions")
	print("[live2d_smoke] motions=", motions)
	print("[live2d_smoke] OK")
	quit(0)
