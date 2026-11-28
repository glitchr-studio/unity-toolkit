#!/usr/bin/env python3
"""Copy the Forge Toolkit's decoupled features into a plugin, under the plugin's namespace, at build time.

A plugin ships without the toolkit (the Asset Store installs no dependency of one asset on another), so the features
every plugin shares are copied into it instead of referenced: the toolkit's files are the master, the plugin's copies
are generated from them, headed "generated: do not edit", and refreshed before every build (CI, make, the toolkit's
PackagePublisher check). Nobody maintains a copy by hand. With the toolkit installed beside the plugin nothing clashes
(two namespaces), and the toolkit still finds the plugin's pages by convention, not by type.

Features (the package's choice):
  welcome    Editor/Welcome/WelcomeWindow.cs, McpLink.cs, WelcomeSettings.cs (the Welcome page; McpLink offers Forge
             MCP when it is installed)
  tutorial   Editor/Welcome/TutorialWindow.cs (the Tutorial page)
  layout     Editor/Layout/PluginLayout.cs (apply and save the plugin's .wlt editor layout)
  support    Editor/Support/SupportWindow.cs (Report a Problem; a Welcome copy opens the one of its own namespace)
  hud        Runtime/Hud/HudAttribute.cs, HudPanel.cs (the [Hud] attribute and the rows it makes in a game's panel)
  orbit      Runtime/OrbitView.cs (the orbit every Forge camera shares, as numbers: turn, zoom, the camera's or the content's rotation)
  hudkit     Runtime/Hud/HudBar.cs, HudSections.cs, HudParts.cs, HudHandle.cs, HudSwitches.cs, HudWheel.cs (a HUD's bar,
             folding sections, reset and slider marks, handles between blocks, rows of switches, the wheel without Play)
  tour       Runtime/Hud/HudTour.cs (a scene told in steps for learners: the step's panel, its points and code, a
             timeline of the steps; HUD parts placed at a corner, an edge or the middle: ScreenPlace)
A file under Runtime/ is the plugin's runtime code: its copy takes the package's namespace without a closing
".Editor" (SimWeaver.Editor: SimWeaver). The toolkit's newer files are in Forge.Toolkit, its older in GlitchArt.Studio:
a master file is in one of the two.
Each decoupled package also gets Editor/ForgeEmbedded.cs: constants (toolkit version, features, a stamp of the master
files) by which the toolkit recognises a decoupled plugin and whether its copies are current. The toolkit's own
Decouple (Tools > Forge Toolkit > Decouple Plugins) writes the same bytes: change both together.

What a package embeds is said in its package.json (Package Manager ignores fields it does not know):
  "glitchr": { "namespace": "TileWeaver.Editor", "embed": ["welcome", "layout"] }

Usage:
  embed_features.py <package dir> [...]            copy into each package as its package.json says
  embed_features.py --check <package dir> [...]    exit 1 when a copy differs from the master (nothing written)
  embed_features.py <package dir> --namespace X --embed welcome,layout     without a package.json section
The copies keep their paths and their .meta files (script ids); a new copy gets a .meta whose GUID is derived from
the package and the path, so it is the same on every machine.
"""
import hashlib, json, os, re, sys

TOOLKIT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
MASTER_NAMESPACE = "GlitchArt.Studio"
MASTER_NAMESPACES = (MASTER_NAMESPACE, "Forge.Toolkit")
FEATURES = {
    "welcome": ["Editor/Welcome/WelcomeWindow.cs", "Editor/Welcome/McpLink.cs", "Editor/Welcome/WelcomeSettings.cs"],
    "tutorial": ["Editor/Welcome/TutorialWindow.cs"],
    "layout": ["Editor/Layout/PluginLayout.cs"],
    "support": ["Editor/Support/SupportWindow.cs"],
    "hud": ["Runtime/Hud/HudAttribute.cs", "Runtime/Hud/HudPanel.cs"],
    "orbit": ["Runtime/OrbitView.cs"],
    "hudkit": ["Runtime/Hud/HudBar.cs", "Runtime/Hud/HudSections.cs", "Runtime/Hud/HudParts.cs", "Runtime/Hud/HudHandle.cs", "Runtime/Hud/HudSwitches.cs", "Runtime/Hud/HudWheel.cs"],
    "tour": ["Runtime/Hud/HudTour.cs", "Runtime/Hud/HudTourEdits.cs", "Runtime/Hud/HudJsonTour.cs", "Runtime/Hud/HudPlayerBar.cs", "Runtime/Hud/HudBar.cs", "Runtime/Hud/HudSwitches.cs"],
    "playerbar": ["Runtime/Hud/HudTour.cs", "Runtime/Hud/HudTourEdits.cs", "Runtime/Hud/HudJsonTour.cs", "Runtime/Hud/HudPlayerBar.cs", "Runtime/Hud/HudBar.cs", "Runtime/Hud/HudSwitches.cs"],
}
META = """fileFormatVersion: 2
guid: {guid}
MonoImporter:
  externalObjects: {{}}
  serializedVersion: 2
  defaultReferences: []
  executionOrder: 0
  icon: {{instanceID: 0}}
  userData:
  assetBundleName:
  assetBundleVariant:
"""
FOLDER_META = """fileFormatVersion: 2
guid: {guid}
folderAsset: yes
DefaultImporter:
  externalObjects: {{}}
  userData:
  assetBundleName:
  assetBundleVariant:
"""


def version():
    return json.load(open(os.path.join(TOOLKIT, "package.json")))["version"]


def namespace_for(rel, namespace):
    """The namespace of a copy: the package's, without its closing ".Editor" for a file of its runtime."""
    return namespace[:-len(".Editor")] if rel.startswith("Runtime/") and namespace.endswith(".Editor") else namespace


def made(rel, namespace):
    src = normalized(rel)
    masters = [m for m in MASTER_NAMESPACES if src.count("namespace " + m) > 0]
    if len(masters) != 1 or src.count("namespace " + masters[0]) != 1:
        sys.exit(f"{rel}: exactly one 'namespace {' or '.join(MASTER_NAMESPACES)}' expected")
    out = src.replace("namespace " + masters[0], "namespace " + namespace_for(rel, namespace))
    for m in MASTER_NAMESPACES:
        if m in out:
            sys.exit(f"{rel}: it still names {m} (a using, a full name): the copy would need the toolkit")
    # THE SAME BYTES AS THE TOOLKIT'S Decouple.Made (Editor/Embed/Decouple.cs): change both together.
    return (f"// Generated from Forge Toolkit {version()} ({rel}): do not edit.\n"
            "// This plugin's own copy, so it needs no toolkit. Change the toolkit's file, then decouple again.\n" + out)


def normalized(rel):
    return open(os.path.join(TOOLKIT, rel), encoding="utf-8").read().lstrip("\ufeff").replace("\r\n", "\n")


def stamp(features):
    """A stamp of the master files of the features (as Decouple.Stamp): equal stamps, copies of the same files."""
    rels = sorted({rel for f in features if f in FEATURES for rel in FEATURES[f]})
    return hashlib.md5("".join(rel + "\n" + normalized(rel) for rel in rels).encode("utf-8")).hexdigest()


CONSTANTS_FILE = "Editor/ForgeEmbedded.cs"


def constants(package, namespace, features):
    """Editor/ForgeEmbedded.cs (as Decouple.Constants): what the toolkit reads to know the plugin is decoupled."""
    return ("// Generated by the Forge Toolkit when this plugin was decoupled: do not edit.\n"
            "// The toolkit reads these constants to know that the plugin carries its own copies, and of what.\n"
            "#if UNITY_EDITOR\n"
            f"namespace {namespace}\n{{\n"
            "    public static class ForgeEmbedded\n    {\n"
            f"        public const string Package = \"{package}\";\n"
            f"        public const string ToolkitVersion = \"{version()}\";\n"
            f"        public const string Features = \"{','.join(features)}\";\n"
            f"        public const string Stamp = \"{stamp(features)}\";\n"
            "    }\n}\n#endif\n")


def guid(package_name, rel):
    return hashlib.md5(f"{package_name}/{rel}".encode()).hexdigest()


def ensure_meta(path, package_name, rel, folder=False):
    meta = path + ".meta"
    if not os.path.exists(meta):
        open(meta, "w").write((FOLDER_META if folder else META).format(guid=guid(package_name, rel)))


def embed(package, namespace=None, features=None, check=False):
    pj = json.load(open(os.path.join(package, "package.json")))
    conf = pj.get("glitchr", {})
    namespace = namespace or conf.get("namespace")
    features = features if features is not None else conf.get("embed", [])
    name = pj["name"]
    if not features:
        print(f"{name}: embeds nothing")
        return True
    if not namespace or not re.fullmatch(r"[A-Za-z_][\w.]*", namespace):
        sys.exit(f"{name}: no valid namespace (package.json glitchr.namespace, or --namespace)")
    unknown = [f for f in features if f not in FEATURES]
    if unknown:
        sys.exit(f"{name}: unknown feature(s) {', '.join(unknown)}; known: {', '.join(FEATURES)}")
    stale = []
    rels = list(dict.fromkeys(rel for feature in features for rel in FEATURES[feature]))   # (a file two features share, once)
    files = [(rel, made(rel, namespace)) for rel in rels]
    files.append((CONSTANTS_FILE, constants(name, namespace, features)))
    for rel, want in files:
            path = os.path.join(package, rel)
            have = open(path, encoding="utf-8").read() if os.path.exists(path) else None
            if have == want:
                continue
            stale.append(rel)
            if check:
                continue
            folder = os.path.dirname(path)
            if not os.path.isdir(folder):
                os.makedirs(folder)
                ensure_meta(folder, name, os.path.dirname(rel), folder=True)
            open(path, "w", encoding="utf-8").write(want)
            ensure_meta(path, name, rel)          # an existing .meta (the script's id) is kept
    word = "differ from" if check else "copied from"
    print(f"{name}: " + (f"{len(stale)} file(s) {word} the toolkit {version()}: {', '.join(stale)}" if stale
                         else f"up to date with the toolkit {version()} ({', '.join(features)})"))
    return not stale


def main():
    args = sys.argv[1:]
    check = "--check" in args
    args = [a for a in args if a != "--check"]
    namespace = features = None
    if "--namespace" in args:
        i = args.index("--namespace"); namespace = args[i + 1]; del args[i:i + 2]
    if "--embed" in args:
        i = args.index("--embed"); features = [f for f in args[i + 1].split(",") if f]; del args[i:i + 2]
    if not args:
        sys.exit(__doc__)
    ok = True
    for package in args:
        if not os.path.isfile(os.path.join(package, "package.json")):
            sys.exit(f"no package.json in {package}")
        ok &= embed(package, namespace, features, check)
    if check and not ok:
        sys.exit(1)


if __name__ == "__main__":
    main()
