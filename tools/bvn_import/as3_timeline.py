"""AS3 timeline & DoSWF deobfuscation parser for Bleach vs Naruto 3.7 SWFs.

Handles:
1. Stripping DoSWF dead branches (``if (!...) { var _temp_... }``), empty switches,
   ``this; //unpopped``, and resolving ``§§push(...)`` / ``§§pop()`` FIFO stack operations.
2. Parsing ``main_mc.as`` fighter & assist variant definitions (``defineAction``,
   movement stats, ``defineBishaFace``, sound bindings).
3. Parsing per-frame ActionScript functions (``frameN()``) into compact JSON-serializable
   AST dicts consumed at runtime by ``TimelineAstVm.cs``.
"""

from __future__ import annotations

import re
from dataclasses import dataclass
from typing import Any


# ---------------------------------------------------------------------------
# Deobfuscation Preprocessor
# ---------------------------------------------------------------------------

def _scan_balanced(text: str, start: int, open_ch: str, close_ch: str) -> int:
    """Return index immediately after the matching closing delimiter, or -1."""
    depth = 0
    i = start
    n = len(text)
    in_str = False
    quote = ""
    while i < n:
        ch = text[i]
        if in_str:
            if ch == "\\":
                i += 2
                continue
            if ch == quote:
                in_str = False
        else:
            if ch in ('"', "'"):
                in_str = True
                quote = ch
            elif ch == open_ch:
                depth += 1
            elif ch == close_ch:
                depth -= 1
                if depth == 0:
                    return i + 1
        i += 1
    return -1


def strip_dead_obfuscation(src: str) -> str:
    """Strip DoSWF dead branches, ``_temp_*`` junk blocks, and ``this; //unpopped``."""
    src = re.sub(r'^[ \t]*this;\s*//unpopped[^\n]*\n?', '', src, flags=re.MULTILINE)
    out: list[str] = []
    i = 0
    n = len(src)
    if_pat = re.compile(r'[ \t]*if\s*\(')
    real_markers = ('$', 'gotoAnd', 'stop(', 'play(', 'defineAction', 'addFrameScript', 'visible')

    while i < n:
        if src[i] in ' \ti':
            m = if_pat.match(src, i)
            if m:
                paren_start = m.end() - 1
                paren_end = _scan_balanced(src, paren_start, '(', ')')
                if paren_end != -1:
                    cond = src[paren_start:paren_end]
                    k = paren_end
                    while k < n and src[k] in ' \t\r\n':
                        k += 1
                    if k < n and src[k] == '{':
                        block_end = _scan_balanced(src, k, '{', '}')
                        if block_end != -1:
                            block = src[k:block_end]
                            is_dead_temp = '_temp_' in block
                            is_dead_empty = re.fullmatch(r'\{\s*(?:(?:if|switch)\s*\([^)]*\)\s*\{\s*\}\s*)*\}', block) is not None
                            is_dead_neg = cond.startswith('(!') and not any(mk in block for mk in real_markers)
                            if is_dead_temp or is_dead_empty or is_dead_neg:
                                i = block_end
                                continue
        out.append(src[i])
        i += 1
    return ''.join(out)


def _split_top_statements(body: str) -> list[str]:
    """Split a brace-free body segment or statement block into logical statements while keeping structure."""
    stmts: list[str] = []
    cur: list[str] = []
    depth_paren = 0
    depth_brace = 0
    depth_brack = 0
    in_str = False
    quote = ""
    i = 0
    n = len(body)
    while i < n:
        ch = body[i]
        cur.append(ch)
        if in_str:
            if ch == "\\" and i + 1 < n:
                cur.append(body[i + 1])
                i += 2
                continue
            if ch == quote:
                in_str = False
        else:
            if ch in ('"', "'"):
                in_str = True
                quote = ch
            elif ch == '(':
                depth_paren += 1
            elif ch == ')':
                depth_paren = max(0, depth_paren - 1)
            elif ch == '{':
                depth_brace += 1
            elif ch == '}':
                depth_brace = max(0, depth_brace - 1)
                if depth_paren == 0 and depth_brace == 0 and depth_brack == 0:
                    s = ''.join(cur).strip()
                    if s:
                        stmts.append(s)
                    cur = []
            elif ch == '[':
                depth_brack += 1
            elif ch == ']':
                depth_brack = max(0, depth_brack - 1)
            elif ch == ';' and depth_paren == 0 and depth_brace == 0 and depth_brack == 0:
                s = ''.join(cur).strip()
                if s:
                    stmts.append(s)
                cur = []
        i += 1
    tail = ''.join(cur).strip()
    if tail:
        stmts.append(tail)
    return stmts


def resolve_ffdec_stack(body: str) -> str:
    """Resolve FFDec ``§§push(...)`` / ``§§pop()`` / ``§§findproperty(...)`` inside a function body."""
    if '§§' not in body:
        return body

    # Collapse §§findproperty(X) -> X first so queue holds clean symbols
    body = re.sub(r'§§findproperty\(([^()]+)\)', r'\1', body)
    stmts = _split_top_statements(body)
    queue: list[str] = []
    resolved: list[str] = []

    push_re = re.compile(r'^§§push\((.*)\)\s*;?$', re.DOTALL)
    pop_only_re = re.compile(r'^§§pop\(\)\s*;?$')

    idx = 0
    while idx < len(stmts):
        st = stmts[idx].strip()
        mp = push_re.match(st)
        if mp:
            queue.append(mp.group(1).strip())
            idx += 1
            continue
        if pop_only_re.match(st):
            # Look ahead: if next statement consumes §§pop() and queue would otherwise become empty,
            # this standalone §§pop() was a DoSWF duplicate/phantom stack noise.
            next_st = stmts[idx + 1] if idx + 1 < len(stmts) else ""
            needed_next = next_st.count('§§pop()')
            if needed_next > 0 and len(queue) <= needed_next:
                idx += 1
                continue
            if queue:
                queue.pop(0)
            idx += 1
            continue

        # Replace §§pop() occurrences left-to-right from FIFO queue
        if '§§pop()' in st:
            def _repl(_m: re.Match[str]) -> str:
                if queue:
                    return queue.pop(0)
                return 'false'

            st = re.sub(r'§§pop\(\)', _repl, st)
            # Clean artifact `stop.stop(...)` produced by §§findproperty(stop) -> stop; §§pop().stop()
            st = re.sub(r'\b([A-Za-z_]\w*)\.\1\s*\(', r'\1(', st)

        # Recurse inside block bodies like `if(...) { ... }`
        if '{' in st and st.rstrip().endswith('}'):
            brace_pos = st.find('{')
            head = st[:brace_pos]
            if '§§pop()' in head:
                head = re.sub(r'§§pop\(\)', lambda _m: queue.pop(0) if queue else 'false', head)
            inner = st[brace_pos + 1:-1]
            if '§§' in inner:
                inner = resolve_ffdec_stack(inner)
            st = f"{head}{{\n{inner}\n}}"

        resolved.append(st)
        idx += 1

    return '\n'.join(resolved)


def deobfuscate_as3(src: str) -> str:
    """Clean DoSWF obfuscation from an exported AS3 class string."""
    cleaned = strip_dead_obfuscation(src)
    # Remove decoy §newclass / noise outside functions isn't harmful because function finder targets real signatures
    return cleaned


# ---------------------------------------------------------------------------
# Tokenizer & Recursive-Descent Parser
# ---------------------------------------------------------------------------

_TOKEN_SPEC = [
    ('WS', r'[ \t\r\n]+'),
    ('COMMENT_LINE', r'//[^\n]*'),
    ('COMMENT_BLOCK', r'/\*.*?\*/'),
    ('NUMBER', r'0[xX][0-9a-fA-F]+|(?:\d+\.\d*|\.\d+|\d+)(?:[eE][+-]?\d+)?'),
    ('STRING', r'"(?:\\.|[^"\\])*"|\'(?:\\.|[^\'\\])*\''),
    ('OP3', r'===|!==|>>>'),
    ('OP2', r'==|!=|<=|>=|&&|\|\||\+\+|--|\+=|-=|\*=|/=|<<|>>'),
    ('IDENT', r'[\$_A-Za-z\u0080-\uffff][\$\w\u0080-\uffff]*'),
    ('PUNCT', r'[{}()\[\].,:;?+\-*/%<>!=&|^~]'),
]
_TOKEN_RE = re.compile('|'.join(f'(?P<{name}>{pat})' for name, pat in _TOKEN_SPEC), re.DOTALL)


@dataclass
class Token:
    kind: str
    value: Any


def tokenize(code: str) -> list[Token]:
    """Tokenize cleaned ActionScript 3 source."""
    tokens: list[Token] = []
    for m in _TOKEN_RE.finditer(code):
        kind = m.lastgroup
        raw = m.group()
        if kind in ('WS', 'COMMENT_LINE', 'COMMENT_BLOCK'):
            continue
        if kind == 'NUMBER':
            if raw.lower().startswith('0x'):
                tokens.append(Token('NUMBER', int(raw, 16)))
            elif '.' in raw or 'e' in raw.lower():
                tokens.append(Token('NUMBER', float(raw)))
            else:
                tokens.append(Token('NUMBER', int(raw)))
        elif kind == 'STRING':
            inner = raw[1:-1]
            inner = inner.replace('\\"', '"').replace("\\'", "'").replace('\\\\', '\\').replace('\\n', '\n').replace('\\t', '\t')
            tokens.append(Token('STRING', inner))
        elif kind == 'IDENT':
            if raw == 'true':
                tokens.append(Token('BOOL', True))
            elif raw == 'false':
                tokens.append(Token('BOOL', False))
            elif raw == 'null':
                tokens.append(Token('NULL', None))
            elif raw == 'undefined':
                tokens.append(Token('NULL', None))
            else:
                tokens.append(Token('IDENT', raw))
        else:
            tokens.append(Token(kind, raw))
    tokens.append(Token('EOF', None))
    return tokens


class As3Parser:
    """Recursive-descent parser producing concise dict AST nodes for C# TimelineAstVm."""

    def __init__(self, tokens: list[Token]):
        self.tokens = tokens
        self.pos = 0

    def peek(self, offset: int = 0) -> Token:
        idx = self.pos + offset
        if idx >= len(self.tokens):
            return self.tokens[-1]
        return self.tokens[idx]

    def consume(self, expected: Any = None) -> Token:
        tok = self.peek()
        if expected is not None and tok.value != expected and tok.kind != expected:
            raise SyntaxError(f"Expected {expected!r}, got {tok!r} near pos {self.pos}")
        self.pos += 1
        return tok

    def match(self, val: str) -> bool:
        if self.peek().value == val:
            self.pos += 1
            return True
        return False

    def parse_block(self) -> list[dict[str, Any]]:
        stmts: list[dict[str, Any]] = []
        while self.peek().kind != 'EOF' and self.peek().value != '}':
            if self.match(';'):
                continue
            st = self.parse_statement()
            if st is not None:
                stmts.append(st)
        return stmts

    def parse_statement(self) -> dict[str, Any] | None:
        tok = self.peek()
        if tok.value == '{':
            self.consume('{')
            body = self.parse_block()
            self.consume('}')
            return {'type': 'block', 'body': body}
        if tok.kind == 'IDENT' and tok.value == 'if':
            return self.parse_if()
        if tok.kind == 'IDENT' and tok.value == 'for':
            return self.parse_for()
        if tok.kind == 'IDENT' and tok.value == 'while':
            return self.parse_while()
        if tok.kind == 'IDENT' and tok.value == 'switch':
            return self.parse_switch()
        if tok.kind == 'IDENT' and tok.value == 'try':
            return self.parse_try()
        if tok.kind == 'IDENT' and tok.value in ('var', 'const'):
            return self.parse_var()
        if tok.kind == 'IDENT' and tok.value == 'return':
            self.consume()
            val = None
            if self.peek().value not in (';', '}', 'EOF') and self.peek().kind != 'EOF':
                val = self.parse_expr()
            self.match(';')
            return {'type': 'return', 'value': val}
        if tok.kind == 'IDENT' and tok.value in ('break', 'continue'):
            kw = self.consume().value
            self.match(';')
            return {'type': kw}

        expr = self.parse_expr()
        self.match(';')
        return expr

    def parse_if(self) -> dict[str, Any]:
        self.consume('if')
        self.consume('(')
        cond = self.parse_expr()
        self.consume(')')
        if self.peek().value == '{':
            self.consume('{')
            then_body = self.parse_block()
            self.consume('}')
        else:
            st = self.parse_statement()
            then_body = [st] if st is not None else []
        else_body: list[dict[str, Any]] = []
        if self.peek().kind == 'IDENT' and self.peek().value == 'else':
            self.consume('else')
            if self.peek().value == '{':
                self.consume('{')
                else_body = self.parse_block()
                self.consume('}')
            else:
                st = self.parse_statement()
                else_body = [st] if st is not None else []
        return {'type': 'if', 'cond': cond, 'then': then_body, 'else': else_body}

    def parse_while(self) -> dict[str, Any]:
        self.consume('while')
        self.consume('(')
        cond = self.parse_expr()
        self.consume(')')
        if self.peek().value == '{':
            self.consume('{')
            body = self.parse_block()
            self.consume('}')
        else:
            st = self.parse_statement()
            body = [st] if st is not None else []
        return {'type': 'while', 'cond': cond, 'body': body}

    def parse_for(self) -> dict[str, Any]:
        self.consume('for')
        self.consume('(')
        init = None
        if self.peek().value != ';':
            if self.peek().kind == 'IDENT' and self.peek().value == 'var':
                init = self.parse_var()
            else:
                init = self.parse_expr()
                self.match(';')
        else:
            self.consume(';')
        cond = None
        if self.peek().value != ';':
            cond = self.parse_expr()
        self.consume(';')
        step = None
        if self.peek().value != ')':
            step = self.parse_expr()
        self.consume(')')
        if self.peek().value == '{':
            self.consume('{')
            body = self.parse_block()
            self.consume('}')
        else:
            st = self.parse_statement()
            body = [st] if st is not None else []
        return {'type': 'for', 'init': init, 'cond': cond, 'step': step, 'body': body}

    def parse_switch(self) -> dict[str, Any]:
        self.consume('switch')
        self.consume('(')
        expr = self.parse_expr()
        self.consume(')')
        self.consume('{')
        cases: list[dict[str, Any]] = []
        default_body: list[dict[str, Any]] = []
        while self.peek().value != '}' and self.peek().kind != 'EOF':
            if self.peek().kind == 'IDENT' and self.peek().value == 'case':
                self.consume('case')
                val = self.parse_expr()
                self.consume(':')
                body: list[dict[str, Any]] = []
                while self.peek().value != '}' and not (self.peek().kind == 'IDENT' and self.peek().value in ('case', 'default')) and self.peek().kind != 'EOF':
                    st = self.parse_statement()
                    if st is not None:
                        body.append(st)
                cases.append({'value': val, 'body': body})
            elif self.peek().kind == 'IDENT' and self.peek().value == 'default':
                self.consume('default')
                self.consume(':')
                while self.peek().value != '}' and not (self.peek().kind == 'IDENT' and self.peek().value in ('case', 'default')) and self.peek().kind != 'EOF':
                    st = self.parse_statement()
                    if st is not None:
                        default_body.append(st)
            else:
                self.pos += 1
        self.match('}')
        return {'type': 'switch', 'expr': expr, 'cases': cases, 'default': default_body}

    def parse_try(self) -> dict[str, Any]:
        self.consume('try')
        self.consume('{')
        body = self.parse_block()
        self.consume('}')
        while self.peek().kind == 'IDENT' and self.peek().value == 'catch':
            self.consume('catch')
            self.consume('(')
            while self.peek().value != ')' and self.peek().kind != 'EOF':
                self.consume()
            self.consume(')')
            self.consume('{')
            self.parse_block()
            self.consume('}')
        if self.peek().kind == 'IDENT' and self.peek().value == 'finally':
            self.consume('finally')
            self.consume('{')
            body = body + self.parse_block()
            self.consume('}')
        return {'type': 'block', 'body': body}

    def parse_var(self) -> dict[str, Any]:
        self.consume()  # var / const
        name = self.consume('IDENT').value
        if self.match(':'):
            self.consume()  # type annotation or *
        init = None
        if self.match('='):
            init = self.parse_expr()
        self.match(';')
        return {'type': 'var', 'name': name, 'value': init}

    def parse_expr(self) -> dict[str, Any]:
        return self.parse_assign()

    def parse_assign(self) -> dict[str, Any]:
        left = self.parse_ternary()
        op = self.peek().value
        if op in ('=', '+=', '-=', '*=', '/='):
            self.consume()
            right = self.parse_assign()
            return {'type': 'assign', 'op': op, 'target': left, 'value': right}
        return left

    def parse_ternary(self) -> dict[str, Any]:
        cond = self.parse_or()
        if self.match('?'):
            t_val = self.parse_expr()
            self.consume(':')
            f_val = self.parse_ternary()
            return {'type': 'ternary', 'cond': cond, 'then': t_val, 'else': f_val}
        return cond

    def parse_or(self) -> dict[str, Any]:
        left = self.parse_and()
        while self.peek().value == '||':
            op = self.consume().value
            right = self.parse_and()
            left = {'type': 'binop', 'op': op, 'left': left, 'right': right}
        return left

    def parse_and(self) -> dict[str, Any]:
        left = self.parse_bitor()
        while self.peek().value == '&&':
            op = self.consume().value
            right = self.parse_bitor()
            left = {'type': 'binop', 'op': op, 'left': left, 'right': right}
        return left

    def parse_bitor(self) -> dict[str, Any]:
        left = self.parse_bitxor()
        while self.peek().value == '|':
            op = self.consume().value
            right = self.parse_bitxor()
            left = {'type': 'binop', 'op': op, 'left': left, 'right': right}
        return left

    def parse_bitxor(self) -> dict[str, Any]:
        left = self.parse_bitand()
        while self.peek().value == '^':
            op = self.consume().value
            right = self.parse_bitand()
            left = {'type': 'binop', 'op': op, 'left': left, 'right': right}
        return left

    def parse_bitand(self) -> dict[str, Any]:
        left = self.parse_eq()
        while self.peek().value == '&':
            op = self.consume().value
            right = self.parse_eq()
            left = {'type': 'binop', 'op': op, 'left': left, 'right': right}
        return left

    def parse_eq(self) -> dict[str, Any]:
        left = self.parse_cmp()
        while self.peek().value in ('==', '!=', '===', '!=='):
            op = self.consume().value
            right = self.parse_cmp()
            left = {'type': 'binop', 'op': op, 'left': left, 'right': right}
        return left

    def parse_cmp(self) -> dict[str, Any]:
        left = self.parse_shift()
        while self.peek().value in ('<', '<=', '>', '>=') or (
            self.peek().kind == 'IDENT' and self.peek().value in ('as', 'is', 'in', 'instanceof')
        ):
            op = self.consume().value
            right = self.parse_shift()
            if op == 'as':
                continue
            left = {'type': 'binop', 'op': op, 'left': left, 'right': right}
        return left

    def parse_shift(self) -> dict[str, Any]:
        left = self.parse_add()
        while self.peek().value in ('<<', '>>', '>>>'):
            op = self.consume().value
            right = self.parse_add()
            left = {'type': 'binop', 'op': op, 'left': left, 'right': right}
        return left

    def parse_add(self) -> dict[str, Any]:
        left = self.parse_mul()
        while self.peek().value in ('+', '-'):
            op = self.consume().value
            right = self.parse_mul()
            left = {'type': 'binop', 'op': op, 'left': left, 'right': right}
        return left

    def parse_mul(self) -> dict[str, Any]:
        left = self.parse_unary()
        while self.peek().value in ('*', '/', '%'):
            op = self.consume().value
            right = self.parse_unary()
            left = {'type': 'binop', 'op': op, 'left': left, 'right': right}
        return left

    def parse_unary(self) -> dict[str, Any]:
        if self.peek().value in ('!', '-', '+', '~', '++', '--'):
            op = self.consume().value
            arg = self.parse_unary()
            return {'type': 'unop', 'op': op, 'arg': arg}
        if self.peek().kind == 'IDENT' and self.peek().value in ('typeof', 'new'):
            op = self.consume().value
            arg = self.parse_unary()
            return {'type': 'unop', 'op': op, 'arg': arg}
        return self.parse_postfix()

    def parse_postfix(self) -> dict[str, Any]:
        expr = self.parse_primary()
        while True:
            val = self.peek().value
            if val == '.':
                self.consume('.')
                prop = self.consume('IDENT').value
                expr = {'type': 'member', 'object': expr, 'property': prop}
            elif val == '[':
                self.consume('[')
                index = self.parse_expr()
                self.consume(']')
                expr = {'type': 'index', 'object': expr, 'index': index}
            elif val == '(':
                self.consume('(')
                args: list[dict[str, Any]] = []
                while self.peek().value != ')' and self.peek().kind != 'EOF':
                    args.append(self.parse_expr())
                    if not self.match(','):
                        break
                self.consume(')')
                expr = {'type': 'call', 'callee': expr, 'args': args}
            elif val in ('++', '--'):
                op = self.consume().value
                expr = {'type': 'postop', 'op': op, 'arg': expr}
            else:
                break
        return expr

    def parse_primary(self) -> dict[str, Any]:
        tok = self.peek()
        if tok.kind in ('NUMBER', 'STRING', 'BOOL', 'NULL'):
            self.consume()
            return {'type': 'literal', 'value': tok.value}
        if tok.kind == 'IDENT':
            self.consume()
            if tok.value == 'function':
                # Inline anonymous callback function(...):void { ... }
                self.consume('(')
                params: list[str] = []
                while self.peek().value != ')' and self.peek().kind != 'EOF':
                    p = self.consume('IDENT').value
                    if self.match(':'):
                        self.consume()
                    params.append(p)
                    if not self.match(','):
                        break
                self.consume(')')
                if self.match(':'):
                    self.consume()
                self.consume('{')
                body = self.parse_block()
                self.consume('}')
                return {'type': 'func', 'params': params, 'body': body}
            return {'type': 'ident', 'name': tok.value}
        if tok.value == '(':
            self.consume('(')
            expr = self.parse_expr()
            self.consume(')')
            return expr
        if tok.value == '{':
            self.consume('{')
            entries: list[tuple[str, dict[str, Any]]] = []
            while self.peek().value != '}' and self.peek().kind != 'EOF':
                k_tok = self.peek()
                if k_tok.value == '(':
                    self.consume('(')
                    inner = self.peek()
                    if inner.kind in ('STRING', 'IDENT'):
                        key = str(self.consume().value)
                    else:
                        raise SyntaxError(f"Expected object key inside parens, got {inner!r}")
                    self.consume(')')
                elif k_tok.kind in ('STRING', 'IDENT'):
                    key = str(self.consume().value)
                else:
                    raise SyntaxError(f"Expected object key, got {k_tok!r}")
                self.consume(':')
                val = self.parse_expr()
                entries.append((key, val))
                if not self.match(','):
                    break
            self.consume('}')
            return {'type': 'object', 'entries': entries}
        if tok.value == '[':
            self.consume('[')
            items: list[dict[str, Any]] = []
            while self.peek().value != ']' and self.peek().kind != 'EOF':
                items.append(self.parse_expr())
                if not self.match(','):
                    break
            self.consume(']')
            return {'type': 'array', 'items': items}
        raise SyntaxError(f"Unexpected token {tok!r} at pos {self.pos}")


def parse_as3_block(code: str) -> list[dict[str, Any]]:
    """Deobfuscate, resolve FFDec stack ops, tokenize, and parse an AS3 block."""
    cleaned = deobfuscate_as3(code)
    cleaned = resolve_ffdec_stack(cleaned)
    tokens = tokenize(cleaned)
    parser = As3Parser(tokens)
    return parser.parse_block()


def eval_static_literal(node: dict[str, Any] | None) -> Any:
    """Convert static literal/object/array AST nodes into Python values."""
    if node is None:
        return None
    t = node.get('type')
    if t == 'literal':
        return node['value']
    if t == 'unop' and node.get('op') == '-':
        v = eval_static_literal(node.get('arg'))
        if isinstance(v, (int, float)):
            return -v
    if t == 'object':
        return {k: eval_static_literal(v) for k, v in node.get('entries', [])}
    if t == 'array':
        return [eval_static_literal(v) for v in node.get('items', [])]
    return None


def _extract_functions(src: str) -> list[tuple[str, str]]:
    """Return ``(func_name, raw_body)`` pairs from an AS3 class string."""
    cleaned = deobfuscate_as3(src)
    results: list[tuple[str, str]] = []
    fn_re = re.compile(r'(?:internal|public|private|protected)\s+function\s+(\w+)\s*\([^)]*\)(?:\s*:\s*[\w*]+)?\s*\{')
    for m in fn_re.finditer(cleaned):
        name = m.group(1)
        start = m.end() - 1
        end = _scan_balanced(cleaned, start, '{', '}')
        if end != -1:
            raw_body = cleaned[start + 1:end - 1]
            results.append((name, resolve_ffdec_stack(raw_body)))
    return results


def _callee_chain(node: dict[str, Any]) -> list[str]:
    parts: list[str] = []
    cur = node
    while cur.get('type') == 'member':
        parts.append(cur['property'])
        cur = cur['object']
    if cur.get('type') == 'ident':
        parts.append(cur['name'])
    parts.reverse()
    return parts


def parse_main_mc_fighter(src: str) -> dict[int, dict[str, Any]]:
    """Parse ``main_mc.as`` into ``{frame_num: {props, hits, sounds, bishaFaces}}`` for fighter variants."""
    frames: dict[int, dict[str, Any]] = {}
    for fn_name, body in _extract_functions(src):
        m = re.fullmatch(r'frame(\d+)', fn_name)
        if not m:
            continue
        fnum = int(m.group(1))
        ast = parse_as3_block(body)
        props: dict[str, Any] = {}
        hits: dict[str, dict[str, Any]] = {}
        bisha_faces: dict[str, str] = {}
        sounds: dict[str, list[str]] = {}
        extra_stmts: list[dict[str, Any]] = []

        def _walk(stmts: list[dict[str, Any]]) -> None:
            for st in stmts:
                if not isinstance(st, dict):
                    continue
                stype = st.get('type')
                if stype == 'assign':
                    chain = _callee_chain(st['target'])
                    if '$fighter_ctrler' in chain and len(chain) >= 2:
                        prop = chain[-1]
                        val = eval_static_literal(st['value'])
                        if val is not None:
                            props[prop] = val
                elif stype == 'call':
                    chain = _callee_chain(st['callee'])
                    leaf = chain[-1] if chain else ''
                    args = [eval_static_literal(a) for a in st.get('args', [])]
                    if leaf == 'defineAction' and len(args) >= 2 and isinstance(args[0], str) and isinstance(args[1], dict):
                        hits[args[0]] = args[1]
                    elif leaf == 'defineBishaFace' and len(args) >= 2:
                        bisha_faces[str(args[0])] = str(args[1])
                    elif leaf in ('defineHurtSound', 'defineHurtFlySound', 'defineDieSound'):
                        sounds[leaf] = [str(a) for a in args if a is not None]
                    elif leaf not in ('stop', 'initMc') and any(
                        c in ('$mc_ctrler', '$fighter_ctrler', '$effect_ctrler') for c in chain
                    ):
                        extra_stmts.append(st)
                elif stype == 'if':
                    _walk(st.get('then', []))
                    _walk(st.get('else', []))

        _walk(ast)
        if props or hits or bisha_faces or sounds or extra_stmts:
            frames[fnum] = {
                'frame': fnum,
                'props': props,
                'hits': hits,
                'bishaFaces': bisha_faces,
                'sounds': sounds,
                'extraStmts': extra_stmts,
            }
    return frames


def parse_main_mc_assist(src: str) -> dict[str, Any]:
    """Parse assist ``main_mc.as`` returning ``{actions, timeline}``."""
    actions: dict[str, dict[str, Any]] = {}
    timeline: dict[int, list[dict[str, Any]]] = {}
    for fn_name, body in _extract_functions(src):
        ast = parse_as3_block(body)
        if fn_name == 'defineActions':
            for st in ast:
                if st.get('type') == 'call':
                    chain = _callee_chain(st['callee'])
                    if chain and chain[-1] == 'defineAction':
                        args = [eval_static_literal(a) for a in st.get('args', [])]
                        if len(args) >= 2 and isinstance(args[0], str) and isinstance(args[1], dict):
                            actions[args[0]] = args[1]
        else:
            m = re.fullmatch(r'frame(\d+)', fn_name)
            if m and ast:
                timeline[int(m.group(1))] = ast
    return {'actions': actions, 'timeline': timeline}


def parse_sprite_timeline_scripts(src: str) -> dict[int, list[dict[str, Any]]]:
    """Parse ``frameN()`` timeline actions from a fighter ``mc`` or attacker AS3 class."""
    timeline: dict[int, list[dict[str, Any]]] = {}
    for fn_name, body in _extract_functions(src):
        m = re.fullmatch(r'frame(\d+)', fn_name)
        if not m:
            continue
        fnum = int(m.group(1))
        ast = parse_as3_block(body)
        if ast:
            timeline[fnum] = ast
    return timeline
