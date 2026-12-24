"""Numbers for README.src.md, read out of the code so the page cannot drift from the DLL (used by libs-Tools/readme-forge)."""
import os
import re

ROOT = os.path.dirname(os.path.abspath(__file__))

RUNE_SEALS = {
    "ᚱ": "the name", "ᛞ": "what is new", "ᚾ": "what to know first", "ᛉ": "the server holding the world",
    "ᛖ": "each player's own pace", "ᛇ": "what lasts while you are away", "ᚨ": "the panel that tells you",
    "ᛃ": "the numbers", "ᚠ": "the tools", "ᚷ": "who needs it", "ᛗ": "the other mods", "ᛚ": "the settings", "ᛟ": "the thanks",
}

ROWS = [("MaxSendRatePerPlayerKiB", "Top send rate per player", " KiB/s"), ("ServerUploadLimitMiB", "Everyone together", " MiB/s")]


def _read(*parts):
    with open(os.path.join(ROOT, *parts), encoding="utf-8") as f:
        return f.read()


def _const(pattern, *parts):
    m = re.search(pattern, _read(*parts))
    if not m:
        raise SystemExit(f"readme_gen: {pattern!r} not found in {'/'.join(parts)}")
    return m.group(1)


def ledger(forge=None):
    config = _read("src", "Core", "NoodlesConfig.cs")
    out = ["| Dial | Setting | Default |", "|---|---|---|"]
    for key, label, unit in ROWS:
        m = re.search(r'main\.Bind\(\w+\.\w+, ?"' + key + r'", ([0-9.]+)', config)
        if not m:
            raise SystemExit(f"readme_gen: {key} is not bound in NoodlesConfig.cs")
        out.append(f"| {label} | `{key}` | **{m.group(1)}{unit}** |")
    out.append(f"| Creatures handed to a better ping | fixed | at most **{_const(r'MaxSwitchesPerPass = ([0-9]+)', 'src', 'Ownership', 'LatencyAwareOwnership.cs')}** every 2 s |")
    playfab = _const(r"VanillaPlayFabTimeoutSec = ([0-9]+)f", "src", "Transport", "Timeouts.cs")
    out.append(f"| Crossplay connection timeout | fixed | never under **{playfab} s**, vanilla's own |")
    return "\n".join(out)
