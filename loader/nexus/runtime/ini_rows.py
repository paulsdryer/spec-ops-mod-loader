import re

INI_PAIRS = [("DefaultWeapon.ini", "SRWeapon.ini", "DefaultWeapon"), ("DefaultPawn.ini", "SRPawn.ini", "DefaultPawn"),
             ("DefaultDataStore.ini", "SRDataStore.ini", "DefaultDataStore"),
             ("DefaultWeaponEasy.ini", "SRWeaponEasy.ini", "DefaultWeaponEasy"),
             ("DefaultWeaponHard.ini", "SRWeaponHard.ini", "DefaultWeaponHard"),
             ("DefaultWeaponInsane.ini", "SRWeaponInsane.ini", "DefaultWeaponInsane")]

def _norm(v):
    """A value as compared / as the generated SR*.ini writes it: no trailing ';' comment, no surrounding quotes."""
    v = re.sub(r"\s*;.*$", "", v.strip())
    return v[1:-1] if len(v) >= 2 and v[0] == v[-1] == '"' else v

def edit_ini_text(text, rows, ours, notes):
    """text with each (section, key, stock values, new values) row applied. A key already at the new values is left; a
    key we own (ours) is never changed; any other value than the stock one fails. New sections go at the end."""
    nl = "\r\n" if "\r\n" in text else "\n"
    lines = text.split(nl)
    for sec, key, old, new in rows:
        heads = [i for i, ln in enumerate(lines) if ln.strip() == "[%s]" % sec]
        if not heads:
            assert not old, "[%s] is missing (stock %s=%s)" % (sec, key, old)
            while lines and not lines[-1].strip():
                lines.pop()
            lines += ["", "[%s]" % sec] + ["%s=%s" % (key, v) for v in new] + [""]
            notes.append("+[%s] %s" % (sec, key))
            continue
        assert len(heads) == 1, "[%s] found %d times" % (sec, len(heads))
        a = heads[0] + 1
        b = next((i for i in range(a, len(lines)) if lines[i].strip().startswith("[")), len(lines))
        pat = re.compile(r"^(\s*" + re.escape(key) + r"\s*=\s*)(.*)$")
        hits = [i for i in range(a, b) if pat.match(lines[i])]
        cur = [_norm(pat.match(lines[i]).group(2)) for i in hits]
        if cur == [_norm(v) for v in new]:
            continue
        if (sec, key) in ours:
            notes.append("[%s] %s ours kept (%s)" % (sec, key, cur))
            continue
        assert cur == [_norm(v) for v in old], "[%s] %s is %s, want stock %s" % (sec, key, cur, old)
        for k, i in enumerate(hits[:len(new)]):
            lines[i] = pat.match(lines[i]).group(1) + new[k]
        if len(new) > len(hits):
            at = hits[-1] if hits else max([i for i in range(a, b) if lines[i].strip() and not lines[i].strip().startswith(";")] or [a - 1])
            for k, v in enumerate(new[len(hits):]):
                lines.insert(at + 1 + k, "%s=%s" % (key, v))
        for i in reversed(hits[len(new):]):
            del lines[i]
        notes.append("[%s] %s %s -> %s" % (sec, key, ",".join(old) or "unset", ",".join(new) or "removed"))
    return nl.join(lines)

def _section_lines(text, sec):
    nl = "\r\n" if "\r\n" in text else "\n"
    lines = text.split(nl)
    heads = [i for i, ln in enumerate(lines) if ln.strip() == "[%s]" % sec]
    if not heads:
        return None
    assert len(heads) == 1, "[%s] found %d times" % (sec, len(heads))
    a = heads[0] + 1
    b = next((i for i in range(a, len(lines)) if lines[i].strip().startswith("[")), len(lines))
    return lines[a:b]

def merged(text, sec, key):
    """A key's values the way the generated SR*.ini holds them: the last plain 'key=' line (a repeated plain key keeps
    only its last value), then the '+key=' lines not already in the list ('+' adds unique), all as plain 'key=' lines."""
    lines = _section_lines(text, sec)
    if lines is None:
        return []
    plain = re.compile(r"^\s*" + re.escape(key) + r"\s*=\s*(.*)$")
    plus = re.compile(r"^\s*\+" + re.escape(key) + r"\s*=\s*(.*)$")
    other = re.compile(r"^\s*[-.!]" + re.escape(key) + r"\s*=")
    vals, adds = [], []
    for ln in lines:
        assert not other.match(ln), "[%s] %s: '-' / '.' / '!' array lines are not handled" % (sec, key)
        m = plain.match(ln)
        if m:
            vals = [_norm(m.group(1))]
        m = plus.match(ln)
        if m:
            adds.append(_norm(m.group(1)))
    for v in adds:
        if v not in vals:
            vals.append(v)
    return vals

def sr_rows(before, after, rows):
    """The SR*.ini rows for the Default*.ini rows: every touched key's merged values before / after the Default edit."""
    out, seen = [], set()
    for sec, key, old, new in rows:
        k = key.lstrip("+")
        if (sec, k) in seen:
            continue
        seen.add((sec, k))
        a, b = merged(before, sec, k), merged(after, sec, k)
        if a != b:
            out.append((sec, k, a, b))
    return out