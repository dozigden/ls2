# Run from the LS2 root with godot --headless --script build/ExportGodotNames.gd
extends SceneTree

func _initialize() -> void:
	var names := ClassDB.get_class_list()
	for id in range(1, TYPE_MAX):
		var type := type_string(id)
		if not names.has(type):
			names.append(type)
	for method in ClassDB.class_get_method_list("RefCounted"):
		names.append(method.name)
	names.sort()
	var file := FileAccess.open("src/LS2.Cli/GodotNames.txt", FileAccess.WRITE)
	if not file:
		printerr("Cannot write Godot names: ", FileAccess.get_open_error())
		quit(1)
		return
	file.store_line("\n".join(names))
	file.close()
	quit()
