extends RefCounted
static func run(_n: Node) -> void:
	for kind: String in PropKit.KINDS:
		var line := "%-14s" % kind
		for lod in 2:
			var m: Mesh = PropKit.mesh(kind, lod)
			var v := 0
			var t := 0
			for s in m.get_surface_count():
				var arr := m.surface_get_arrays(s)
				v += (arr[Mesh.ARRAY_VERTEX] as PackedVector3Array).size()
				t += (arr[Mesh.ARRAY_INDEX] as PackedInt32Array).size() / 3
			line += "  lod%d %6d v %6d t" % [lod, v, t]
		print(line)
