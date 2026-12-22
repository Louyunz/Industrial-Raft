#!/usr/bin/env python3
"""
Scan a C# codebase for large repeated code blocks that are not encapsulated
into helper functions.

Detects two complementary patterns:
  1. Repeated control-flow blocks (for / foreach / while / if / switch / try)
     using consistent per-block alpha-renaming (Type-2 clones) plus token
     sequence similarity clustering within the same file/method (Type-3 clones).
  2. Repeated multi-line statement sequences (copy-pasted code chunks outside
     a single control-flow block) across the same file or different files.

Examples:
  python scripts/scan-duplicate-blocks.py
  python scripts/scan-duplicate-blocks.py --path src/IndustrialRaft/Systems
  python scripts/scan-duplicate-blocks.py --min-block-lines 6 --similarity 0.82
  python scripts/scan-duplicate-blocks.py --json report.json --fail-on-match
"""

from __future__ import annotations

import argparse
import dataclasses
import difflib
import hashlib
import json
import os
import re
import sys
from collections import defaultdict
from pathlib import Path
from typing import Dict, Iterable, List, Optional, Sequence, Set, Tuple

if hasattr(sys.stdout, "reconfigure"):
    sys.stdout.reconfigure(encoding="utf-8", errors="replace")
if hasattr(sys.stderr, "reconfigure"):
    sys.stderr.reconfigure(encoding="utf-8", errors="replace")


DEFAULT_EXCLUDE_DIRS = {
    ".git", ".vs", ".vscode", ".idea",
    "bin", "obj", "build", "builds", "dist", "out",
    "libs", "node_modules", "__pycache__",
    "Library", "Temp", "Logs", "UserSettings",
    "MemoryCaptures", "Recordings",
}

CS_KEYWORDS = {
    "abstract", "as", "base", "bool", "break", "byte", "case", "catch", "char",
    "checked", "class", "const", "continue", "decimal", "default", "delegate",
    "do", "double", "else", "enum", "event", "explicit", "extern", "false",
    "finally", "fixed", "float", "for", "foreach", "goto", "if", "implicit",
    "in", "int", "interface", "internal", "is", "lock", "long", "namespace",
    "new", "null", "object", "operator", "out", "override", "params", "private",
    "protected", "public", "readonly", "ref", "return", "sbyte", "sealed",
    "short", "sizeof", "stackalloc", "static", "string", "struct", "switch",
    "this", "throw", "true", "try", "typeof", "uint", "ulong", "unchecked",
    "unsafe", "ushort", "using", "var", "virtual", "void", "volatile", "while",
    "async", "await", "nameof", "yield", "where", "partial", "get", "set",
}

CONTROL_KEYWORDS = {"for", "foreach", "while", "if", "switch", "try"}

# C# tokenizer: comments, strings, chars, numbers, identifiers, multi-char ops, single-char punctuation
TOKEN_RE = re.compile(
    r"""
    (?P<COMMENT_BLOCK>/\*[\s\S]*?\*/)
    |(?P<COMMENT_LINE>//[^\n]*)
    |(?P<PREPROC>^\s*\#[^\n]*)
    |(?P<VERBATIM_STR>(?:\$@|@\$|@)"(?:""|[^"])*")
    |(?P<STRING>\$?"(?:\\.|[^"\\])*")
    |(?P<CHAR>'(?:\\.|[^'\\])*')
    |(?P<NUMBER>\b0[xX][0-9a-fA-F_]+[uUlL]*\b|\b\d[\d_]*(?:\.[\d_]+)?(?:[eE][+-]?\d+)?[fFdDmMuUlL]*\b)
    |(?P<IDENT>@?[A-Za-z_][A-Za-z0-9_]*)
    |(?P<OP>=>|\?\?=|\?\?|\?\.|==|!=|<=|>=|&&|\|\||\+\+|--|\+=|-=|\*=|/=|%=|&=|\|=|\^=|<<=|>>=|<<|>>|::)
    |(?P<PUNCT>[{}\[\]().,;:\+\-\*/%&|\^!~<>=?])
    |(?P<NEWLINE>\n)
    |(?P<WS>[ \t\r]+)
    |(?P<OTHER>.)
    """,
    re.VERBOSE | re.MULTILINE,
)


@dataclasses.dataclass(frozen=True)
class Token:
    kind: str       # KEYWORD, IDENT, NUMBER, STRING, OP, PUNCT
    value: str
    line: int       # 1-based


@dataclasses.dataclass
class CodeBlock:
    file_path: str
    rel_path: str
    enclosing_type: str
    enclosing_method: str
    control_kind: str
    start_line: int
    end_line: int
    code_lines: int
    tok_start: int
    tok_end: int
    raw_tokens: Tuple[Token, ...]
    alpha_tokens: Tuple[str, ...]
    blind_tokens: Tuple[str, ...]
    alpha_hash: str
    header_preview: str
    distinct_idents: Tuple[str, ...]


@dataclasses.dataclass
class BlockCluster:
    cluster_type: str       # "same-method" | "same-file" | "cross-file"
    match_kind: str         # "Type-2 (结构完全一致)" | "Type-3 (高度相似)"
    similarity: float
    blocks: List[CodeBlock]
    avg_lines: float
    reducible_lines: int


@dataclasses.dataclass
class SequenceMatch:
    rel_path: str
    enclosing_method: str
    start_line: int
    end_line: int
    line_count: int


@dataclasses.dataclass
class SequenceCluster:
    cluster_type: str
    occurrences: List[SequenceMatch]
    line_count: int
    reducible_lines: int
    preview: str


def tokenize_csharp(source: str) -> List[Token]:
    tokens: List[Token] = []
    line = 1
    for m in TOKEN_RE.finditer(source):
        kind = m.lastgroup
        val = m.group()
        if kind == "NEWLINE":
            line += 1
            continue
        if kind in ("WS", "COMMENT_LINE", "PREPROC", "OTHER"):
            continue
        if kind == "COMMENT_BLOCK":
            line += val.count("\n")
            continue
        if kind == "VERBATIM_STR":
            tokens.append(Token("STRING", val, line))
            line += val.count("\n")
            continue
        if kind in ("STRING", "CHAR"):
            tokens.append(Token("STRING", val, line))
            continue
        if kind == "NUMBER":
            tokens.append(Token("NUMBER", val, line))
            continue
        if kind == "IDENT":
            if val in CS_KEYWORDS:
                tokens.append(Token("KEYWORD", val, line))
            else:
                tokens.append(Token("IDENT", val, line))
            continue
        if kind in ("OP", "PUNCT"):
            tokens.append(Token(kind, val, line))
    return tokens


def alpha_normalize(tokens: Sequence[Token]) -> Tuple[Tuple[str, ...], Tuple[str, ...], Tuple[str, ...]]:
    """
    Returns:
      - alpha_tokens: consistent positional renaming ($1, $2, ...) preserving data-flow
      - blind_tokens: coarse normalization ($ID, $NUM, $STR) for fast Type-3 similarity
      - distinct_idents: ordered unique identifiers encountered in this block
    """
    ident_map: Dict[str, str] = {}
    alpha: List[str] = []
    blind: List[str] = []
    idents: List[str] = []

    for tok in tokens:
        if tok.kind == "IDENT":
            sym = ident_map.get(tok.value)
            if sym is None:
                sym = f"${len(ident_map) + 1}"
                ident_map[tok.value] = sym
                idents.append(tok.value)
            alpha.append(sym)
            blind.append("$ID")
        elif tok.kind == "NUMBER":
            alpha.append("$NUM")
            blind.append("$NUM")
        elif tok.kind == "STRING":
            alpha.append("$STR")
            blind.append("$STR")
        else:
            alpha.append(tok.value)
            blind.append(tok.value)

    return tuple(alpha), tuple(blind), tuple(idents)


def find_matching_delim(tokens: Sequence[Token], open_idx: int, open_ch: str, close_ch: str) -> int:
    depth = 0
    n = len(tokens)
    for i in range(open_idx, n):
        v = tokens[i].value
        if v == open_ch:
            depth += 1
        elif v == close_ch:
            depth -= 1
            if depth == 0:
                return i
    return -1


def infer_scope_header(tokens: Sequence[Token], brace_idx: int) -> Tuple[str, str]:
    """
    Inspect tokens immediately preceding '{' at brace_idx to classify whether
    this '{' opens a namespace, type (class/struct/interface), method, or control block.
    Returns (scope_kind, name).
    """
    # Walk backwards to previous ';', '{', or '}'
    start = brace_idx - 1
    paren_depth = 0
    bracket_depth = 0
    while start >= 0:
        v = tokens[start].value
        if v == ")":
            paren_depth += 1
        elif v == "(":
            paren_depth -= 1
        elif v == "]":
            bracket_depth += 1
        elif v == "[":
            bracket_depth -= 1
        elif paren_depth == 0 and bracket_depth == 0 and v in (";", "{", "}"):
            start += 1
            break
        start -= 1
    if start < 0:
        start = 0

    header = tokens[start:brace_idx]
    if not header:
        return ("other", "")

    # Strip leading attributes [ ... ]
    idx = 0
    while idx < len(header) and header[idx].value == "[":
        close = find_matching_delim(header, idx, "[", "]")
        if close < 0:
            break
        idx = close + 1
    header = header[idx:]
    if not header:
        return ("other", "")

    values = [t.value for t in header]

    if "namespace" in values:
        ns_idx = values.index("namespace")
        name = "".join(t.value for t in header[ns_idx + 1:])
        return ("namespace", name or "namespace")

    for kw in ("class", "struct", "interface", "enum"):
        if kw in values:
            k_idx = values.index(kw)
            name = header[k_idx + 1].value if k_idx + 1 < len(header) else kw
            return ("type", name)

    first = values[0]
    if first in CONTROL_KEYWORDS or first in ("else", "catch", "finally", "do", "lock", "using"):
        return ("control", first)

    # Method / constructor / operator: has '(' ... ')' before '{' (possibly with ': base(...)' or 'where ...')
    if "(" in values and ")" in values:
        # Exclude lambda '=>' or assignment '=' before '('
        first_paren = values.index("(")
        prefix = header[:first_paren]
        if any(t.value in ("=", "=>", "return", "new") for t in prefix):
            return ("other", "")
        # Find identifier right before '(' (skipping generic <...>)
        p = first_paren - 1
        if p >= 0 and prefix[p].value == ">":
            angle = 0
            while p >= 0:
                if prefix[p].value == ">":
                    angle += 1
                elif prefix[p].value == "<":
                    angle -= 1
                    if angle == 0:
                        p -= 1
                        break
                p -= 1
        if p >= 0 and prefix[p].kind == "IDENT":
            return ("method", prefix[p].value)

    if first in ("get", "set"):
        return ("accessor", first)

    return ("other", "")


def extract_file_blocks_and_methods(
    file_path: Path,
    rel_path: str,
    min_block_lines: int,
    min_block_tokens: int,
) -> Tuple[List[CodeBlock], List[Token], List[str], List[Tuple[int, int, str]]]:
    """
    Returns:
      - blocks: control-flow CodeBlocks meeting size thresholds
      - tokens: full file token stream
      - source_lines: raw lines of the file (0-indexed)
      - method_ranges: list of (start_line, end_line, "Type.Method")
    """
    try:
        source = file_path.read_text(encoding="utf-8-sig", errors="replace")
    except OSError:
        return [], [], [], []

    source_lines = source.splitlines()
    tokens = tokenize_csharp(source)
    if not tokens:
        return [], tokens, source_lines, []

    blocks: List[CodeBlock] = []
    method_ranges: List[Tuple[int, int, str]] = []

    # Track active enclosing scopes by brace close index
    # Stack entries: (close_brace_idx, scope_kind, name)
    scope_stack: List[Tuple[int, str, str]] = []

    def current_type_and_method() -> Tuple[str, str]:
        types = [name for _, k, name in scope_stack if k == "type"]
        methods = [name for _, k, name in scope_stack if k in ("method", "accessor")]
        t_name = ".".join(types) if types else Path(rel_path).stem
        m_name = methods[-1] if methods else "<top-level>"
        return t_name, m_name

    i = 0
    n = len(tokens)
    while i < n:
        # Pop scopes that closed before i
        while scope_stack and i > scope_stack[-1][0]:
            scope_stack.pop()

        tok = tokens[i]

        # Push brace scopes for types / methods
        if tok.value == "{":
            close_idx = find_matching_delim(tokens, i, "{", "}")
            if close_idx > i:
                s_kind, s_name = infer_scope_header(tokens, i)
                scope_stack.append((close_idx, s_kind, s_name))
                if s_kind == "method":
                    t_name, _ = current_type_and_method()
                    method_ranges.append((tokens[i].line, tokens[close_idx].line, f"{t_name}.{s_name}"))
            i += 1
            continue

        # Detect control-flow blocks inside methods
        if tok.kind == "KEYWORD" and tok.value in CONTROL_KEYWORDS:
            # Skip 'else if' as a separate block if we want, or allow it; here we check header
            ctrl_kind = tok.value
            j = i + 1
            if ctrl_kind in ("for", "foreach", "while", "if", "switch"):
                if j < n and tokens[j].value == "(":
                    close_paren = find_matching_delim(tokens, j, "(", ")")
                    if close_paren < 0:
                        i += 1
                        continue
                    body_start = close_paren + 1
                else:
                    i += 1
                    continue
            else:
                # try
                body_start = j

            if body_start < n and tokens[body_start].value == "{":
                body_end = find_matching_delim(tokens, body_start, "{", "}")
                if body_end > body_start:
                    block_tokens = tuple(tokens[i:body_end + 1])
                    start_line = tokens[i].line
                    end_line = tokens[body_end].line
                    distinct_code_lines = len({t.line for t in block_tokens})

                    if distinct_code_lines >= min_block_lines and len(block_tokens) >= min_block_tokens:
                        alpha_toks, blind_toks, idents = alpha_normalize(block_tokens)
                        alpha_hash = hashlib.sha1(" ".join(alpha_toks).encode("utf-8")).hexdigest()[:16]
                        t_name, m_name = current_type_and_method()
                        header_text = source_lines[start_line - 1].strip() if 0 <= start_line - 1 < len(source_lines) else ""
                        if len(header_text) > 90:
                            header_text = header_text[:87] + "..."

                        blocks.append(CodeBlock(
                            file_path=str(file_path),
                            rel_path=rel_path,
                            enclosing_type=t_name,
                            enclosing_method=f"{t_name}.{m_name}",
                            control_kind=ctrl_kind,
                            start_line=start_line,
                            end_line=end_line,
                            code_lines=distinct_code_lines,
                            tok_start=i,
                            tok_end=body_end,
                            raw_tokens=block_tokens,
                            alpha_tokens=alpha_toks,
                            blind_tokens=blind_toks,
                            alpha_hash=alpha_hash,
                            header_preview=header_text,
                            distinct_idents=idents,
                        ))
        i += 1

    return blocks, tokens, source_lines, method_ranges


def _is_nested_inside(inner: CodeBlock, outer: CodeBlock) -> bool:
    return (
        inner.rel_path == outer.rel_path
        and inner.tok_start > outer.tok_start
        and inner.tok_end <= outer.tok_end
    )


def _token_similarity(a: Tuple[str, ...], b: Tuple[str, ...]) -> float:
    la, lb = len(a), len(b)
    if la == 0 or lb == 0:
        return 0.0
    # Quick upper-bound length filter
    if min(la, lb) / max(la, lb) < 0.55:
        return 0.0
    return difflib.SequenceMatcher(None, a, b, autojunk=False).ratio()


def cluster_control_blocks(
    all_blocks: List[CodeBlock],
    similarity_threshold: float,
) -> List[BlockCluster]:
    """
    Two-stage clustering:
      Stage 1: Group exact Type-2 clones by alpha_hash across the whole codebase.
      Stage 2: Within each file (same control_kind), merge near-duplicate (Type-3)
               blocks & clusters whose blind_tokens similarity >= similarity_threshold.
               This catches cases like `PowerGridManager.Topology.cs` where 10 loops
               are exact Type-2 clones and 3-4 sibling loops differ by 1 condition or
               1 method call.
    Then suppress inner nested clusters whose blocks are strictly inside an already
    reported outer cluster.
    """
    # Union-Find over block indices
    n = len(all_blocks)
    parent = list(range(n))

    def find(x: int) -> int:
        while parent[x] != x:
            parent[x] = parent[parent[x]]
            x = parent[x]
        return x

    def union(a: int, b: int) -> None:
        ra, rb = find(a), find(b)
        if ra != rb:
            parent[rb] = ra

    # Stage 1: exact Type-2 hash grouping
    by_hash: Dict[str, List[int]] = defaultdict(list)
    for idx, blk in enumerate(all_blocks):
        by_hash[blk.alpha_hash].append(idx)

    for idxs in by_hash.values():
        if len(idxs) >= 2:
            first = idxs[0]
            for other in idxs[1:]:
                union(first, other)

    # Stage 2: Type-3 near-duplicate clustering within the same file & control_kind
    # Use anchor-checked merging (every merged member must be >= threshold to the
    # group's anchor) to prevent transitive chaining drift.
    if similarity_threshold < 1.0:
        by_file_kind: Dict[Tuple[str, str], List[int]] = defaultdict(list)
        for idx, blk in enumerate(all_blocks):
            by_file_kind[(blk.rel_path, blk.control_kind)].append(idx)

        for (_rel, _kind), idxs in by_file_kind.items():
            # Map each current root -> (anchor_idx, group_size)
            root_members: Dict[int, List[int]] = defaultdict(list)
            for idx in idxs:
                root_members[find(idx)].append(idx)
            # Process larger exact groups first as anchors
            ordered_roots = sorted(
                root_members.keys(),
                key=lambda r: (len(root_members[r]), all_blocks[root_members[r][0]].code_lines),
                reverse=True,
            )
            anchors: List[int] = []
            for r in ordered_roots:
                cand_idx = root_members[r][0]
                bc = all_blocks[cand_idx]
                best_anchor: Optional[int] = None
                best_sim = 0.0
                for anch_idx in anchors:
                    ba = all_blocks[anch_idx]
                    if _is_nested_inside(ba, bc) or _is_nested_inside(bc, ba):
                        continue
                    sim = _token_similarity(ba.blind_tokens, bc.blind_tokens)
                    if sim >= similarity_threshold and sim > best_sim:
                        alpha_sim = _token_similarity(ba.alpha_tokens, bc.alpha_tokens)
                        if alpha_sim >= max(0.65, similarity_threshold - 0.10):
                            best_sim = sim
                            best_anchor = anch_idx
                if best_anchor is not None:
                    union(best_anchor, cand_idx)
                else:
                    anchors.append(cand_idx)

    # Collect groups
    groups: Dict[int, List[CodeBlock]] = defaultdict(list)
    for idx, blk in enumerate(all_blocks):
        groups[find(idx)].append(blk)

    raw_clusters: List[BlockCluster] = []
    for blks in groups.values():
        # Filter out overlapping nested blocks inside the same cluster
        blks.sort(key=lambda b: (b.rel_path, b.start_line, -(b.end_line - b.start_line)))
        filtered: List[CodeBlock] = []
        for b in blks:
            if any(_is_nested_inside(b, kept) for kept in filtered):
                continue
            filtered.append(b)
        if len(filtered) < 2:
            continue

        # Classify scope
        files = {b.rel_path for b in filtered}
        methods = {(b.rel_path, b.enclosing_method) for b in filtered}
        if len(methods) == 1:
            ctype = "same-method"
        elif len(files) == 1:
            ctype = "same-file"
        else:
            ctype = "cross-file"

        # Match kind & average similarity
        hashes = {b.alpha_hash for b in filtered}
        if len(hashes) == 1:
            match_kind = "Type-2 (结构完全一致)"
            sim_val = 1.0
        else:
            match_kind = "Type-3 (结构高度相似)"
            ref = filtered[0]
            sims = [_token_similarity(ref.blind_tokens, b.blind_tokens) for b in filtered[1:]]
            sim_val = sum(sims) / len(sims) if sims else 1.0

        avg_lines = sum(b.end_line - b.start_line + 1 for b in filtered) / len(filtered)
        reducible = int(round((len(filtered) - 1) * avg_lines))
        raw_clusters.append(BlockCluster(
            cluster_type=ctype,
            match_kind=match_kind,
            similarity=sim_val,
            blocks=filtered,
            avg_lines=avg_lines,
            reducible_lines=reducible,
        ))

    # Suppress nested inner clusters when >= 70% of their blocks are inside already-kept outer blocks
    raw_clusters.sort(key=lambda c: (c.reducible_lines, c.avg_lines), reverse=True)
    kept_clusters: List[BlockCluster] = []
    kept_blocks_by_file: Dict[str, List[CodeBlock]] = defaultdict(list)
    for cand in raw_clusters:
        nested_count = 0
        for cb in cand.blocks:
            if any(_is_nested_inside(cb, ob) for ob in kept_blocks_by_file.get(cb.rel_path, ())):
                nested_count += 1
        if nested_count / len(cand.blocks) >= 0.70:
            continue
        kept_clusters.append(cand)
        for cb in cand.blocks:
            kept_blocks_by_file[cb.rel_path].append(cb)

    return kept_clusters


def _method_for_line(method_ranges: List[Tuple[int, int, str]], line: int, fallback: str) -> str:
    best: Optional[Tuple[int, str]] = None
    for s, e, name in method_ranges:
        if s <= line <= e:
            span = e - s
            if best is None or span < best[0]:
                best = (span, name)
    return best[1] if best else fallback


def _is_boilerplate_lines(norm_lines: Sequence[str]) -> bool:
    """Filter out using blocks, pure field/property/enum declarations, or pure braces."""
    meaningful = 0
    for ln in norm_lines:
        stripped = ln.strip()
        if not stripped or stripped in ("{", "}", "};", "else", "else {"):
            continue
        if stripped.startswith("using ") or stripped.startswith("case ") or stripped.startswith("break ;"):
            continue
        meaningful += 1
    if meaningful < max(4, len(norm_lines) // 2):
        return True
    # Reject sequences with zero function calls or control keywords (pure data / field lists)
    joined = " ".join(norm_lines)
    if "(" not in joined and "=" not in joined:
        return True
    return False


def detect_repeated_sequences(
    file_records: List[Tuple[str, List[Token], List[str], List[Tuple[int, int, str]]]],
    min_seq_lines: int,
    covered_spans: Dict[str, List[Tuple[int, int]]],
) -> List[SequenceCluster]:
    """
    Sliding-window normalized-line duplicate detector for repeated code chunks
    that aren't a single control-flow block (e.g., repeated setup/UI/mesh/serialization code).
    """
    # Build per-file list of (line_no, normalized_line_str)
    file_norm_lines: Dict[str, List[Tuple[int, str]]] = {}
    file_raw_lines: Dict[str, List[str]] = {}
    file_methods: Dict[str, List[Tuple[int, int, str]]] = {}

    for rel_path, tokens, raw_lines, method_ranges in file_records:
        by_line: Dict[int, List[Token]] = defaultdict(list)
        for tok in tokens:
            by_line[tok.line].append(tok)

        norm_list: List[Tuple[int, str]] = []
        for ln in sorted(by_line.keys()):
            toks = by_line[ln]
            # Skip single-brace lines so formatting differences don't inflate line counts
            if len(toks) == 1 and toks[0].value in ("{", "}"):
                continue
            # Skip 'using ...;' lines
            if toks[0].value == "using" and toks[-1].value == ";":
                continue
            parts = []
            for t in toks:
                if t.kind == "IDENT":
                    parts.append("$ID")
                elif t.kind == "NUMBER":
                    parts.append("$NUM")
                elif t.kind == "STRING":
                    parts.append("$STR")
                else:
                    parts.append(t.value)
            norm_list.append((ln, " ".join(parts)))

        file_norm_lines[rel_path] = norm_list
        file_raw_lines[rel_path] = raw_lines
        file_methods[rel_path] = method_ranges

    # Hash windows of size min_seq_lines
    window_map: Dict[str, List[Tuple[str, int]]] = defaultdict(list)
    for rel_path, norm_list in file_norm_lines.items():
        m = len(norm_list)
        if m < min_seq_lines:
            continue
        for i in range(m - min_seq_lines + 1):
            chunk = [norm_list[k][1] for k in range(i, i + min_seq_lines)]
            if _is_boilerplate_lines(chunk):
                continue
            h = hashlib.sha1("\n".join(chunk).encode("utf-8")).hexdigest()[:16]
            window_map[h].append((rel_path, i))

    # Extend maximal matches from duplicated windows
    seen_pairs: Set[Tuple[str, int, str, int]] = set()
    # Group maximal spans by their extended hash
    extended_groups: Dict[str, Dict[Tuple[str, int, int], SequenceMatch]] = defaultdict(dict)

    for h, occs in window_map.items():
        if len(occs) < 2 or len(occs) > 80:
            continue
        # Only extend from start of maximal run (avoid repeating extension at every offset)
        for a_idx in range(len(occs)):
            fa, ia = occs[a_idx]
            la_list = file_norm_lines[fa]
            for b_idx in range(a_idx + 1, len(occs)):
                fb, ib = occs[b_idx]
                if fa == fb and abs(ia - ib) < min_seq_lines:
                    continue
                lb_list = file_norm_lines[fb]

                # If previous line also matches, this is not the maximal start
                if ia > 0 and ib > 0 and la_list[ia - 1][1] == lb_list[ib - 1][1]:
                    continue

                pair_key = (fa, ia, fb, ib)
                if pair_key in seen_pairs:
                    continue
                seen_pairs.add(pair_key)

                # Extend forward
                length = min_seq_lines
                max_len = min(len(la_list) - ia, len(lb_list) - ib)
                while length < max_len and la_list[ia + length][1] == lb_list[ib + length][1]:
                    if fa == fb and ia + length >= ib:
                        break
                    length += 1

                span_a_start = la_list[ia][0]
                span_a_end = la_list[ia + length - 1][0]
                span_b_start = lb_list[ib][0]
                span_b_end = lb_list[ib + length - 1][0]

                # Skip if BOTH spans are already largely covered by Detector A control blocks
                if _is_covered(fa, span_a_start, span_a_end, covered_spans) and _is_covered(
                    fb, span_b_start, span_b_end, covered_spans
                ):
                    continue

                ext_text = "\n".join(la_list[ia + k][1] for k in range(length))
                ext_hash = hashlib.sha1(ext_text.encode("utf-8")).hexdigest()[:16]

                for f_cur, s_ln, e_ln in ((fa, span_a_start, span_a_end), (fb, span_b_start, span_b_end)):
                    key = (f_cur, s_ln, e_ln)
                    if key not in extended_groups[ext_hash]:
                        meth = _method_for_line(file_methods[f_cur], s_ln, Path(f_cur).stem)
                        extended_groups[ext_hash][key] = SequenceMatch(
                            rel_path=f_cur,
                            enclosing_method=meth,
                            start_line=s_ln,
                            end_line=e_ln,
                            line_count=e_ln - s_ln + 1,
                        )

    clusters: List[SequenceCluster] = []
    for ext_hash, match_dict in extended_groups.items():
        matches = sorted(match_dict.values(), key=lambda m: (m.rel_path, m.start_line))
        # Drop overlapping matches within the same file
        deduped: List[SequenceMatch] = []
        for m in matches:
            if any(
                k.rel_path == m.rel_path and not (m.end_line < k.start_line or m.start_line > k.end_line)
                for k in deduped
            ):
                continue
            deduped.append(m)
        if len(deduped) < 2:
            continue

        files = {m.rel_path for m in deduped}
        methods = {(m.rel_path, m.enclosing_method) for m in deduped}
        if len(methods) == 1:
            ctype = "same-method"
        elif len(files) == 1:
            ctype = "same-file"
        else:
            ctype = "cross-file"

        avg_len = int(round(sum(m.line_count for m in deduped) / len(deduped)))
        reducible = (len(deduped) - 1) * avg_len
        first = deduped[0]
        raw = file_raw_lines[first.rel_path]
        preview = raw[first.start_line - 1].strip() if 0 <= first.start_line - 1 < len(raw) else ""
        if len(preview) > 90:
            preview = preview[:87] + "..."

        clusters.append(SequenceCluster(
            cluster_type=ctype,
            occurrences=deduped,
            line_count=avg_len,
            reducible_lines=reducible,
            preview=preview,
        ))

    # Suppress sequence clusters when >= 65% of their occurrences are already covered by higher-ranked clusters
    clusters.sort(key=lambda c: (c.reducible_lines, c.line_count), reverse=True)
    kept: List[SequenceCluster] = []
    kept_spans: Dict[str, List[Tuple[int, int]]] = defaultdict(list)
    for cand in clusters:
        covered_cnt = sum(
            1 for cm in cand.occurrences
            if _is_covered(cm.rel_path, cm.start_line, cm.end_line, kept_spans)
        )
        if covered_cnt / len(cand.occurrences) >= 0.65:
            continue
        kept.append(cand)
        for cm in cand.occurrences:
            kept_spans[cm.rel_path].append((cm.start_line, cm.end_line))

    return kept


def _is_covered(rel_path: str, start: int, end: int, covered: Dict[str, List[Tuple[int, int]]]) -> bool:
    spans = covered.get(rel_path)
    if not spans:
        return False
    total = max(1, end - start + 1)
    overlap = 0
    for cs, ce in spans:
        lo = max(start, cs)
        hi = min(end, ce)
        if hi >= lo:
            overlap += hi - lo + 1
    return (overlap / total) >= 0.70


def collect_cs_files(root: Path, scan_target: Path, exclude_dirs: Set[str]) -> List[Path]:
    if scan_target.is_file():
        return [scan_target] if scan_target.suffix.lower() == ".cs" else []

    files: List[Path] = []
    for dirpath, dirnames, filenames in os.walk(scan_target):
        dirnames[:] = [d for d in dirnames if d not in exclude_dirs]
        for fname in filenames:
            if fname.lower().endswith(".cs"):
                files.append(Path(dirpath) / fname)
    files.sort()
    return files


def summarize_varying_idents(blocks: Sequence[CodeBlock], max_items: int = 8) -> str:
    """Show the main identifiers that change across occurrences (helpful for deciding helper parameters)."""
    if len(blocks) < 2:
        return ""
    common = set(blocks[0].distinct_idents)
    for b in blocks[1:]:
        common &= set(b.distinct_idents)
    varying: List[str] = []
    seen: Set[str] = set()
    for b in blocks:
        # Pick the first non-common identifier that looks like a collection/type/entity (len > 2)
        for ident in b.distinct_idents:
            if ident not in common and len(ident) > 2 and ident not in seen:
                seen.add(ident)
                varying.append(ident)
                break
    if not varying:
        return ""
    suffix = f" ... (+{len(varying) - max_items})" if len(varying) > max_items else ""
    return ", ".join(varying[:max_items]) + suffix


def parse_args(argv: Sequence[str]) -> argparse.Namespace:
    default_root = Path(__file__).resolve().parent.parent
    parser = argparse.ArgumentParser(
        description="检测 C# 项目中大段重复使用但未封装为函数的代码块（支持 Type-2 参数化重复与 Type-3 高度相似块）。"
    )
    parser.add_argument(
        "--root",
        type=Path,
        default=default_root,
        help=f"项目根目录 (默认: {default_root})",
    )
    parser.add_argument(
        "--path",
        type=str,
        default="src",
        help="相对于根目录的扫描路径或单个 .cs 文件 (默认: src)",
    )
    parser.add_argument(
        "--min-block-lines",
        type=int,
        default=5,
        help="控制流块 (for/foreach/if/while/switch/try) 最小有效代码行数 (默认: 5)",
    )
    parser.add_argument(
        "--min-block-tokens",
        type=int,
        default=25,
        help="控制流块最小 Token 数 (默认: 25)",
    )
    parser.add_argument(
        "--min-seq-lines",
        type=int,
        default=8,
        help="普通连续语句块最小有效代码行数 (默认: 8)",
    )
    parser.add_argument(
        "--similarity",
        type=float,
        default=0.80,
        help="同文件 Type-3 相似块聚类阈值 0.0~1.0，设为 1.0 则只查完全一致结构 (默认: 0.80)",
    )
    parser.add_argument(
        "--min-reducible",
        type=int,
        default=12,
        help="报告阈值：单组至少可消减的重复行数 (默认: 12)",
    )
    parser.add_argument(
        "--top",
        type=int,
        default=20,
        help="每类最多展示前 N 组热点 (默认: 20)",
    )
    scope_group = parser.add_mutually_exclusive_group()
    scope_group.add_argument(
        "--same-file-only",
        action="store_true",
        help="只报告同一文件/同一方法内的重复代码块",
    )
    scope_group.add_argument(
        "--cross-file-only",
        action="store_true",
        help="只报告跨文件的重复代码块",
    )
    parser.add_argument(
        "--json",
        type=Path,
        default=None,
        help="将完整检测结果导出为 JSON 文件",
    )
    parser.add_argument(
        "--fail-on-match",
        action="store_true",
        help="若检测到超过阈值的重复热点，以退出码 1 结束（适合 CI）",
    )
    return parser.parse_args(argv)


def main(argv: Sequence[str]) -> int:
    args = parse_args(argv)
    root = args.root.resolve()
    scan_target = Path(args.path)
    if not scan_target.is_absolute():
        scan_target = (root / scan_target).resolve()

    if not scan_target.exists():
        print(f"错误: 扫描路径不存在: {scan_target}", file=sys.stderr)
        return 2

    cs_files = collect_cs_files(root, scan_target, DEFAULT_EXCLUDE_DIRS)
    if not cs_files:
        print(f"未在 {scan_target} 下找到任何 .cs 文件。")
        return 0

    all_blocks: List[CodeBlock] = []
    file_records: List[Tuple[str, List[Token], List[str], List[Tuple[int, int, str]]]] = []

    for fpath in cs_files:
        try:
            rel = str(fpath.relative_to(root))
        except ValueError:
            rel = str(fpath)
        blocks, tokens, raw_lines, method_ranges = extract_file_blocks_and_methods(
            fpath, rel, args.min_block_lines, args.min_block_tokens
        )
        all_blocks.extend(blocks)
        file_records.append((rel, tokens, raw_lines, method_ranges))

    # Detector A: Repeated control-flow blocks (Type-2 & Type-3)
    block_clusters = cluster_control_blocks(all_blocks, args.similarity)

    def scope_ok(ctype: str) -> bool:
        if args.same_file_only:
            return ctype in ("same-method", "same-file")
        if args.cross_file_only:
            return ctype == "cross-file"
        return True

    block_clusters = [
        c for c in block_clusters
        if c.reducible_lines >= args.min_reducible and scope_ok(c.cluster_type)
    ]

    # Build covered line spans so Detector B doesn't duplicate Detector A findings
    covered_spans: Dict[str, List[Tuple[int, int]]] = defaultdict(list)
    for c in block_clusters:
        for b in c.blocks:
            covered_spans[b.rel_path].append((b.start_line, b.end_line))

    # Detector B: Repeated multi-line statement sequences
    seq_clusters = detect_repeated_sequences(file_records, args.min_seq_lines, covered_spans)
    seq_clusters = [
        c for c in seq_clusters
        if c.reducible_lines >= args.min_reducible and scope_ok(c.cluster_type)
    ]

    total_block_reducible = sum(c.reducible_lines for c in block_clusters)
    total_seq_reducible = sum(c.reducible_lines for c in seq_clusters)

    print("=" * 80)
    print("Industrial Raft 重复代码块扫描报告 (未封装函数的重复结构)")
    print("=" * 80)
    print(f"扫描路径   : {scan_target}")
    print(f"扫描文件   : {len(cs_files)} 个 .cs 文件 (分析控制流块 {len(all_blocks)} 个)")
    print(f"阈值配置   : 控制流块 >= {args.min_block_lines} 行 | 相似度 >= {args.similarity:.0%} | 语句序列 >= {args.min_seq_lines} 行 | 可消减 >= {args.min_reducible} 行")
    print(f"检测汇总   : 控制流重复组 {len(block_clusters)} 组 (约可消减 {total_block_reducible} 行) | 语句序列重复组 {len(seq_clusters)} 组 (约可消减 {total_seq_reducible} 行)")
    print()

    # Section 1: Control-flow block clusters
    print(f"[一] 重复控制流块 Top {min(args.top, len(block_clusters))} (for/foreach/if/while/switch/try)")
    print("-" * 80)
    if not block_clusters:
        print("未发现超过阈值的重复控制流块。")
    else:
        for idx, c in enumerate(block_clusters[:args.top], start=1):
            scope_label = {
                "same-method": "同方法内重复",
                "same-file": "同文件内重复",
                "cross-file": "跨文件重复",
            }[c.cluster_type]
            sim_str = f"相似度 {c.similarity:.0%}" if c.similarity < 1.0 else "结构 100% 一致"
            print(
                f"#{idx:02d} [{scope_label}] {c.blocks[0].control_kind} 块 ×{len(c.blocks)} | "
                f"均长 {c.avg_lines:.1f} 行 | 可消减 ~{c.reducible_lines} 行 | {c.match_kind} ({sim_str})"
            )
            varying = summarize_varying_idents(c.blocks)
            if varying:
                print(f"     变化标识符(可提取为参数): {varying}")
            print(f"     首段预览: {c.blocks[0].header_preview}")
            # Group locations compactly by (rel_path, enclosing_method)
            by_loc: Dict[Tuple[str, str], List[str]] = defaultdict(list)
            for b in c.blocks:
                by_loc[(b.rel_path, b.enclosing_method)].append(f"L{b.start_line}-L{b.end_line}")
            for (rpath, meth), spans in by_loc.items():
                span_str = ", ".join(spans[:10])
                if len(spans) > 10:
                    span_str += f" ... (共 {len(spans)} 处)"
                print(f"     位置: {rpath} :: {meth} -> {span_str}")
            print()

    # Section 2: Statement sequence clusters
    print(f"[二] 重复连续语句块 Top {min(args.top, len(seq_clusters))} (非单一控制流块)")
    print("-" * 80)
    if not seq_clusters:
        print("未发现超过阈值的重复连续语句块。")
    else:
        for idx, c in enumerate(seq_clusters[:args.top], start=1):
            scope_label = {
                "same-method": "同方法内重复",
                "same-file": "同文件内重复",
                "cross-file": "跨文件重复",
            }[c.cluster_type]
            print(
                f"#{idx:02d} [{scope_label}] 连续语句 ×{len(c.occurrences)} | "
                f"均长 {c.line_count} 行 | 可消减 ~{c.reducible_lines} 行"
            )
            print(f"     首行预览: {c.preview}")
            by_loc2: Dict[Tuple[str, str], List[str]] = defaultdict(list)
            for m in c.occurrences:
                by_loc2[(m.rel_path, m.enclosing_method)].append(f"L{m.start_line}-L{m.end_line}")
            for (rpath, meth), spans in by_loc2.items():
                span_str = ", ".join(spans[:10])
                if len(spans) > 10:
                    span_str += f" ... (共 {len(spans)} 处)"
                print(f"     位置: {rpath} :: {meth} -> {span_str}")
            print()

    if args.json:
        payload = {
            "scan_target": str(scan_target),
            "scanned_files": len(cs_files),
            "control_block_clusters": [
                {
                    "scope": c.cluster_type,
                    "match_kind": c.match_kind,
                    "similarity": round(c.similarity, 4),
                    "control_kind": c.blocks[0].control_kind,
                    "count": len(c.blocks),
                    "avg_lines": round(c.avg_lines, 1),
                    "reducible_lines": c.reducible_lines,
                    "varying_identifiers": summarize_varying_idents(c.blocks, max_items=30),
                    "preview": c.blocks[0].header_preview,
                    "occurrences": [
                        {
                            "file": b.rel_path,
                            "method": b.enclosing_method,
                            "start_line": b.start_line,
                            "end_line": b.end_line,
                            "code_lines": b.code_lines,
                        }
                        for b in c.blocks
                    ],
                }
                for c in block_clusters
            ],
            "sequence_clusters": [
                {
                    "scope": c.cluster_type,
                    "count": len(c.occurrences),
                    "avg_lines": c.line_count,
                    "reducible_lines": c.reducible_lines,
                    "preview": c.preview,
                    "occurrences": [
                        {
                            "file": m.rel_path,
                            "method": m.enclosing_method,
                            "start_line": m.start_line,
                            "end_line": m.end_line,
                        }
                        for m in c.occurrences
                    ],
                }
                for c in seq_clusters
            ],
        }
        out_path = args.json if args.json.is_absolute() else (root / args.json)
        out_path.write_text(json.dumps(payload, ensure_ascii=False, indent=2), encoding="utf-8")
        print(f"JSON 报告已写入: {out_path}")

    if args.fail_on_match and (block_clusters or seq_clusters):
        return 1
    return 0


if __name__ == "__main__":
    raise SystemExit(main(sys.argv[1:]))
