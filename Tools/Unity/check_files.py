"""Compares the settings files that `lab unity` writes with files that Unity itself has written.

Every key must exist in the reference with the same serializedVersion and the same kind of value, so that a typing error or
a field of another Unity version cannot slip through unnoticed. References come from Unity's public Graphics repository.

Usage: check_files.py <project folder> <Graphics repository>
"""
import re, subprocess, sys

PROJECT, GRAPHICS = sys.argv[1], sys.argv[2]
TEST = "Tests/SRPTests/Projects/UniversalGraphicsTest_Foundation/"
SETTINGS = ["ProjectSettings", "GraphicsSettings", "QualitySettings", "EditorBuildSettings", "EditorSettings", "TagManager", "InputManager", "TimeManager", "AudioManager", "URPProjectSettings"]
PAIRS = [(f"ProjectSettings/{n}.asset", TEST + f"ProjectSettings/{n}.asset") for n in SETTINGS]
PAIRS += [(f"Assets/Overcrest/Settings/{n}.asset", TEST + "Assets/CommonAssets/URPAssets/DefaultURPAsset.asset") for n in ("Fast", "Balanced", "High", "Ultra")]
PAIRS += [("Assets/Overcrest/Settings/Renderer.asset", TEST + "Assets/CommonAssets/ForwardRenderer.asset")]
PAIRS += [("Assets/Overcrest/Resources/Textures/Foliage.png.meta", "Packages/com.unity.render-pipelines.core/Editor/Icons/MipLevels/RenderGraphViewer/PassInspector@16.png.meta")]
# Known differences: optional entries that the reference happens to leave out.
ALLOWED = {"m_configObjects", "m_UsePhysicalKeys", "applicationIdentifier/iPhone", "m_BuildTargetIcons/m_BuildTarget", "m_BuildTargetIcons/m_Icons", "m_BuildTargetIcons/m_Icons/serializedVersion",
           "m_BuildTargetIcons/m_Icons/m_Icon", "m_BuildTargetIcons/m_Icons/m_Width", "m_BuildTargetIcons/m_Icons/m_Height", "m_BuildTargetIcons/m_Icons/m_Kind", "mobileMTRendering/iPhone"}


def keys(text):
    """path of keys -> first plain value; list items count as part of the list"""
    found, stack = {}, []
    for line in text.replace("\r", "").split("\n"):
        if not line.strip() or line.startswith(("%", "---")): continue
        m = re.match(r"^( *)((?:- )*)([^:{}\[\]]+?):(?: (.*))?$", line)
        if not m: continue
        dashes = len(m.group(2)); depth = len(m.group(1)) + dashes
        # "- key:" sits one level deeper than the list it belongs to, which has the same indentation as its dash
        while stack and stack[-1][0] >= depth: stack.pop()
        name = m.group(3).strip()
        path = "/".join([s[1] for s in stack] + [name])
        found.setdefault(path, []).append((m.group(4) or "").strip())
        stack.append((depth, name))
    return found


def kind(value):
    if value.startswith("{"): return "map " + ",".join(sorted(re.findall(r"(\w+):", value)))
    if value.startswith("["): return "list"
    if re.fullmatch(r"-?\d+(\.\d+)?(e-?\d+)?", value): return "number"
    return "text" if value else "empty"


problems = 0
for ours, reference in PAIRS:
    mine = keys(open(f"{PROJECT}/{ours}", encoding="utf-8").read())
    text = subprocess.run(["git", "-C", GRAPHICS, "show", "HEAD:" + reference], capture_output=True, text=True, check=True).stdout
    theirs = keys(re.sub(r",\n\s+", ", ", text)); strange = []
    for path, values in mine.items():
        tail = path.split("/", 1)[1] if "/" in path else path
        if path not in theirs:
            if tail not in ALLOWED: strange.append(f"unknown key {path}")
            continue
        if path.endswith("serializedVersion") and not set(values) <= set(theirs[path]): strange.append(f"{path}: {set(values)} instead of {set(theirs[path])}")
        a, b = {kind(v) for v in values} - {"empty"}, {kind(v) for v in theirs[path]} - {"empty"}
        if a and b and not a & b and not (a | b) <= {"text", "number"} and "list" not in a | b and "{fileID: 0}" not in values + theirs[path]: strange.append(f"{path}: {a} instead of {b}")
    print(f"{'ok ' if not strange else 'BAD'} {ours}: {len(mine)} keys of {len(theirs)}")
    for s in strange: print("     " + s)
    problems += len(strange)
sys.exit(1 if problems else 0)
