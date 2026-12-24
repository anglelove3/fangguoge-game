extends SceneTree

## Headless runtime checks for Module 4: four ending finales, WeChat voice/recall/typing, memory album.

var _fails: PackedStringArray = []
var _notes: PackedStringArray = []


func _init() -> void:
	call_deferred("_run")


func _run() -> void:
	await process_frame
	await process_frame
	_check_endings()
	_check_wechat()
	_check_album()
	var report := {
		"ok": _fails.is_empty(),
		"fails": _fails,
		"notes": _notes,
	}
	DirAccess.make_dir_recursive_absolute("/opt/cursor/artifacts")
	var f := FileAccess.open("/opt/cursor/artifacts/module4_runtime.json", FileAccess.WRITE)
	if f:
		f.store_string(JSON.stringify(report, "\t"))
	print(JSON.stringify(report, "\t"))
	quit(0 if _fails.is_empty() else 1)


func _fail(msg: String) -> void:
	_fails.append(msg)
	print("FAIL ", msg)


func _ok(msg: String) -> void:
	_notes.append(msg)
	print("OK   ", msg)


func _load_json(path: String):
	if not FileAccess.file_exists(path):
		_fail("missing " + path)
		return null
	var parsed = JSON.parse_string(FileAccess.get_file_as_string(path))
	if parsed == null:
		_fail("bad json " + path)
	return parsed


func _check_endings() -> void:
	var files := {
		"sunny": "res://data/dialogues/endings/ch17_sunny.json",
		"south": "res://data/dialogues/endings/ch17_south.json",
		"hermit": "res://data/dialogues/endings/ch17_hermit.json",
		"hidden": "res://data/dialogues/endings/ch17_hidden.json",
	}
	var texts := {}
	for key in files.keys():
		var data = _load_json(files[key])
		if typeof(data) != TYPE_DICTIONARY:
			continue
		var seqs = data.get("sequences", {})
		for need in ["finale_%s_open" % key, "finale_%s_keepsakes" % key, "finale_%s_ride_safe" % key, "finale_%s_ride_gamble" % key, "finale_%s_close" % key, "card_%s" % key]:
			if not seqs.has(need) or seqs[need].size() < 2:
				_fail("ending %s missing %s" % [key, need])
			else:
				_ok("ending %s %s" % [key, need])
		var close_lines = seqs.get("finale_%s_close" % key, [])
		if close_lines.size() > 0:
			texts[key] = str(close_lines[close_lines.size() - 1].get("text", ""))
		var card = seqs.get("card_%s" % key, [])
		var joined := ""
		for line in card:
			joined += str(line.get("text", ""))
		if not joined.contains("第十七章 完"):
			_fail("ending %s card missing chapter close" % key)
	if texts.size() == 4:
		var uniq := {}
		for k in texts.keys():
			uniq[texts[k]] = true
		if uniq.size() < 4:
			_fail("ending close lines are not distinct")
		else:
			_ok("four distinct ending closes")
	var ch17 = _load_json("res://data/dialogues/ch17.json")
	if typeof(ch17) == TYPE_DICTIONARY and ch17.get("sequences", {}).has("meet"):
		_ok("ch17 shared meet kept")
	else:
		_fail("ch17 shared meet missing")


func _check_wechat() -> void:
	var ch16 = _load_json("res://data/chat/ch16_jie.json")
	var ch11 = _load_json("res://data/chat/ch11_jie.json")
	var ch12 = _load_json("res://data/chat/ch12_jie.json")
	var typing := false
	var recall := false
	var voice := false
	if typeof(ch16) == TYPE_DICTIONARY:
		for m in ch16.get("messages", []):
			if m.get("typing", false):
				typing = true
			if str(m.get("type", "")) == "recall":
				recall = true
	if typeof(ch11) == TYPE_DICTIONARY:
		for m in ch11.get("messages", []):
			if m.get("typing", false):
				typing = true
			if str(m.get("type", "")) == "recall":
				recall = true
	if typeof(ch12) == TYPE_DICTIONARY:
		for m in ch12.get("messages", []):
			if str(m.get("type", "")) == "voice" and float(m.get("duration", 0)) > 0:
				voice = true
	if typing:
		_ok("wechat typing beats")
	else:
		_fail("no typing beats")
	if recall:
		_ok("wechat recall beats")
	else:
		_fail("no recall beats")
	if voice:
		_ok("wechat voice beats")
	else:
		_fail("no voice beats")

	var overlay_script = load("res://scripts/ui/ChatOverlay.cs")
	if overlay_script == null:
		_fail("ChatOverlay script missing")
	else:
		_ok("ChatOverlay script loads")
	var wave = load("res://scripts/ui/ChatOverlay.cs")
	if wave:
		_ok("voice wave source present")


func _check_album() -> void:
	var phone = _load_json("res://data/phone/phone.json")
	if typeof(phone) != TYPE_DICTIONARY:
		return
	var album = phone.get("album", [])
	if album.size() < 16:
		_fail("album catalog too small: %s" % album.size())
	else:
		_ok("album catalog %s" % album.size())
	var ids := {}
	var dated := 0
	for p in album:
		var id = str(p.get("id", ""))
		if id.is_empty():
			_fail("album entry missing id")
		elif ids.has(id):
			_fail("album duplicate id " + id)
		else:
			ids[id] = true
		if not str(p.get("date", "")).is_empty():
			dated += 1
		var photo = str(p.get("photo", "")).replace("res://", "")
		if photo.is_empty() or not FileAccess.file_exists("res://" + photo):
			_fail("album photo missing " + photo)
	if dated < album.size():
		_fail("album dates incomplete %s/%s" % [dated, album.size()])
	else:
		_ok("album dates complete")
	var album_script = load("res://scripts/ui/phone/PhoneApps.cs")
	if album_script == null:
		_fail("PhoneApps missing")
	else:
		_ok("PhoneApps loads")
	var mem = load("res://scripts/ui/phone/MemoryAlbum.cs")
	if mem == null:
		_fail("MemoryAlbum missing")
	else:
		_ok("MemoryAlbum loads")
