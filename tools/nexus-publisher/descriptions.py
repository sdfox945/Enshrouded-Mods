"""Nexus form text, submission BBCode and readback comparisons."""

import re

# Seen in v3 readbacks. A break is part of the preceding newline.
BREAK = re.compile(r"\n<br[ \t]*/?>", re.I)
ESCAPED_BREAK = re.compile(r"&(?:amp;)*lt;br[ \t]*/?&(?:amp;)*gt;", re.I)
HTML = re.compile(r"<(?:/?[A-Za-z][^<>\n]*|![^<>\n]+)>")
CODE = re.compile(r"(\[code(?:=[^\]]*)?\].*?\[/code\]|\[noparse\].*?\[/noparse\])", re.I | re.S)
LIST = re.compile(r"\[list(?:=[^\]]*)?\].*?\[/list\]", re.I | re.S)
ITEM_END = re.compile(r"(\[\*\](?:(?!\[\*\]|\[/\*\]).)*?)\[/\*\](?=\n?(?:\[\*\]|\[/list\]))", re.S | re.I)
PAIRED = re.compile(r"\[(/?)(b|i|u|color|url|list|size|s|quote|img)(?:=[^\]\n]+)?\]", re.I)


def newlines(text):
    return text.replace("\r\n", "\n").replace("\r", "\n")


def _list_items(match):
    # Only remove a closing item marker immediately before the next item or list end.
    return ITEM_END.sub(r"\1", match.group())


def _editor_layout(text):
    text = LIST.sub(_list_items, text)
    # The website can attach the next heading or sentence to the end of a list.
    return re.sub(r"(\[/list\])\n(?=[^\n])", r"\1", text, flags=re.I)


def convert(text, source="auto"):
    """Return the exact submission candidate and a reason to withhold unsafe markup."""
    text = newlines(text)
    parts = CODE.split(text)
    remote = source == "nexus" or (source == "auto" and any(BREAK.search(s) for s in parts[::2]))
    issue = None
    stack = []
    for i in range(0, len(parts), 2):
        value = parts[i]
        if remote:
            value = BREAK.sub("\n", value)
            # One known layer only. Never unescape arbitrary HTML or nested entities.
            value = value.replace("&amp;", "&")
        if ESCAPED_BREAK.search(value):
            issue = "Escaped line-break text requires review against the original BBCode."
        elif HTML.search(value):
            issue = "Ambiguous HTML outside a literal block requires manual review."
        if re.search(r"\[/?(?:code|noparse)(?:=[^\]]*)?\]", value, re.I):
            issue = "Unbalanced literal block requires manual review."
        for closing, tag in PAIRED.findall(value):
            if not closing:
                stack.append(tag.lower())
            elif not stack or stack.pop() != tag.lower():
                issue = "Mismatched BBCode tags require manual review."
        parts[i] = value
    if stack:
        issue = "Unclosed BBCode tags require manual review."
    return "".join(parts), issue


def normalized(text, *, remote=False):
    if text is None:
        return None
    candidate, _ = convert(text, "nexus" if remote else "raw")
    parts = CODE.split(candidate)
    for i in range(0, len(parts), 2):
        parts[i] = _editor_layout(parts[i])
    return "".join(parts)


def equivalent(field, current, intended):
    if not isinstance(current, str) or not isinstance(intended, str):
        return current is intended
    if field == "description":
        if any(ESCAPED_BREAK.search(part) for part in CODE.split(current)[::2]):
            return False
        return normalized(current, remote=True) == normalized(intended)
    if field == "summary":
        return " ".join(current.split()) == " ".join(intended.split())
    return current == intended


CHANGELOG_HEADING = re.compile(r"^#{1,6}[ \t]+(.+?)(?:[ \t]+#+)?$")
CHANGELOG_BULLET = re.compile(r"^[-+*][ \t]+")
CHANGELOG_CATEGORIES = {"added", "changed", "improved", "fixed", "compatibility", "removed", "important notes"}


def format_changelog(text):
    """Convert release-note markup to the lines Nexus renders as list entries."""
    lines = [line.strip() for line in newlines(text).split("\n") if line.strip()]
    headings = [m[1] for line in lines if (m := CHANGELOG_HEADING.fullmatch(line))]
    categories = [h for h in headings if h.casefold() in CHANGELOG_CATEGORIES]
    result = []
    for line in lines:
        heading = CHANGELOG_HEADING.fullmatch(line)
        if heading:
            line = heading[1]
            if line.casefold() in CHANGELOG_CATEGORIES:
                # Keep categories with their notes, even when Nexus flattens the list.
                if not (len(categories) == 1 and line.casefold() == "fixed"
                        and all(re.match(r"(?:Fixed|Improved|Install)\b", CHANGELOG_BULLET.sub("", item))
                                for item in lines if not CHANGELOG_HEADING.fullmatch(item))):
                    line += ":"
                else:
                    continue
        else:
            line = CHANGELOG_BULLET.sub("", line)
        # Protect exact code literals from emphasis/link conversion.
        parts = re.split(r"(`+[^`\n]+`+)", line)
        for index in range(0, len(parts), 2):
            part = re.sub(r"(?<!!)\[([^\[\]\n]+)\]\((https?://[^()\s]+(?:\([^()\s]*\)[^()\s]*)*)\)",
                          r"\1 (\2)", parts[index])
            part = re.sub(r"(?<![\w*])\*\*([^*]+)\*\*(?![\w*])", r"\1", part)
            part = re.sub(r"(?<![\w*])\*([^*]+)\*(?![\w*])", r"\1", part)
            parts[index] = re.sub(r"(?<![\w_])(__|_)([^_]+)\1(?![\w_])", r"\2", part)
        for index in range(1, len(parts), 2):
            literal = re.fullmatch(r"(`+)([^`]+)\1", parts[index])
            if literal:
                parts[index] = literal[2]
        line = "".join(parts)
        if line and line not in result:
            result.append(line)
    return "\n".join(result)


def changelog_matches(entries, text):
    if not isinstance(entries, list) or not all(isinstance(e, str) for e in entries):
        return False
    expected = [line for line in newlines(text).split("\n") if line.strip()]
    actual = [line for line in entries if line.strip()]
    return actual == expected or [line.replace("&amp;", "&") for line in actual] == expected


def comparable_snapshot(snapshot):
    state = dict(snapshot)
    if "description" in state:
        state["description"] = normalized(state["description"], remote=True)
    if isinstance(state.get("summary"), str):
        state["summary"] = " ".join(state["summary"].split())
    return state
