import re

def fmt_camel(s: str) -> str:
    if not s: return s
    parts = re.findall(r'[A-Z]+(?=[A-Z][a-z]|[0-9]|$)|[A-Z][a-z]*|[a-z]+|[0-9]+', s)
    if not parts: return s[0].lower() + s[1:]
    out = parts[0].lower()
    for p in parts[1:]: out += p.capitalize()
    return out

class CodeWriter:
    def __init__(self, default_delim=None):
        self._lines = []
        self.cur_indent = 0
        self.default_delim = default_delim
        self._pad = '    '

    def emit(self, s=None):
        if s is None: self._lines.append(''); return
        self._lines.append(self._pad * self.cur_indent + s if self.cur_indent else s)

    def emit_raw(self, s):
        if not s: return
        for line in s.splitlines() or ['']: self._lines.append(line)

    def trim_last_line_if_empty(self):
        while self._lines and self._lines[-1] == '': self._lines.pop()

    def render(self) -> str:
        return '\n'.join(self._lines) + ('\n' if self._lines else '')

    class _Block:
        def __init__(self, w, before, delim):
            self.w = w; self.before = before
            self.delim = delim if delim is not None else w.default_delim
        def __enter__(self):
            openD = self.delim[0] if self.delim else None
            if self.before and openD: self.w.emit(f'{self.before} {openD}')
            elif self.before: self.w.emit(self.before)
            elif openD: self.w.emit(openD)
            self.w.cur_indent += 1
            return self.w
        def __exit__(self, *a):
            self.w.cur_indent -= 1
            closeD = self.delim[1] if self.delim else None
            if closeD: self.w.emit(closeD)

    def block(self, before=None, delim=None):
        return self._Block(self, before, delim)
