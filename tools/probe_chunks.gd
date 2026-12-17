extends Node
## Debug: build chunks and print what they contain.  -- kx0,kz0,kx1,kz1,lod
func _ready() -> void:
	Terrain.load_maps()
	var a := OS.get_cmdline_user_args()
	var f := (a[0] if a.size() > 0 else "-6,5,-2,8,1").split_floats(",")
	var layout := CityLayout.new()
	layout.generate()
	ChunkBuilder.layout = layout
	for kz in range(int(f[1]), int(f[3]) + 1):
		for kx in range(int(f[0]), int(f[2]) + 1):
			var k := Vector2i(kx, kz)
			var ent: Dictionary = layout.chunks.get(k, {})
			var kinds := []
			for e in ent.get("b", []):
				kinds.append("%s@%s" % [e.kind, e.p])
			var res := ChunkBuilder.build(k, int(f[4]), true)
			var bb := "-"
			if res.has("body"):
				bb = str((res.body as ArrayMesh).get_aabb())
			var props := {}
			for kind in res.inst:
				props[kind] = res.inst[kind].size()
			print(k, " entries ", kinds.slice(0, 6), " body ", bb, " props ", props)
	get_tree().quit()
