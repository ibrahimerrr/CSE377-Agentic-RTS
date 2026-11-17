import json
import math
import re
from collections import Counter
from pathlib import Path
from typing import Any, Dict, List

RAG_DIR = Path(__file__).resolve().parent
KNOWLEDGE_DIR = RAG_DIR / "knowledge"
INDEX_DIR = RAG_DIR / "index"
INDEX_FILE = INDEX_DIR / "knowledge_index.json"

STOPWORDS = {
    "a", "an", "and", "are", "as", "at", "be", "by", "for", "from",
    "has", "he", "in", "is", "it", "its", "of", "on", "or", "that",
    "the", "to", "was", "were", "will", "with", "what", "which", "who",
    "how", "when", "where", "why", "can", "should", "do", "does", "my"
}


def tokenize(text: str) -> List[str]:
    raw_tokens = re.findall(r"[a-z0-9_]+", text.lower())
    tokens: List[str] = []
    for tok in raw_tokens:
        if tok in STOPWORDS or len(tok) < 2:
            continue
        tokens.append(tok)
        # Simple stemming for plurals / common RTS terms
        if tok.endswith("men") and len(tok) > 4:
            tokens.append(tok[:-3] + "man")
        elif tok.endswith("ies") and len(tok) > 4:
            tokens.append(tok[:-3] + "y")
        elif tok.endswith("s") and len(tok) > 3 and not tok.endswith("ss"):
            tokens.append(tok[:-1])
    return tokens


def load_chunks() -> List[Dict[str, Any]]:
    chunks: List[Dict[str, Any]] = []

    # 1. Load units.json (6 records)
    units_path = KNOWLEDGE_DIR / "units.json"
    if units_path.exists():
        units = json.loads(units_path.read_text(encoding="utf-8"))
        for u in units:
            cost_str = f"{u['cost']['wood']} Wood, {u['cost']['food']} Food, {u['cost']['gold']} Gold"
            strong_str = ", ".join(u.get("strong_against", [])) or "None"
            weak_str = ", ".join(u.get("weak_against", [])) or "None"
            text = (
                f"Unit: {u['name']} (unit_type: {u['unit_type']}, source_id: {u['id']}). "
                f"Trained at: {u['trained_at']}. Requires Age2: {u['requires_age_2']}. "
                f"Cost: {cost_str}. Stats: {u['hp']} HP, {u['attack_damage']} Attack Damage, "
                f"{u['armor']} Armor, {u['attack_range']} Range, {u['move_speed']} Speed, "
                f"+{u['bonus_damage']} Counter Bonus Damage. "
                f"Strong against (counters): {strong_str}. Weak against (countered by): {weak_str}. "
                f"Details: {u['description']}"
            )
            chunks.append({
                "source_id": u["id"],
                "category": "unit",
                "title": f"Unit: {u['name']}",
                "text": text,
                "metadata": u
            })

    # 2. Load technologies.json (4 records)
    tech_path = KNOWLEDGE_DIR / "technologies.json"
    if tech_path.exists():
        techs = json.loads(tech_path.read_text(encoding="utf-8"))
        for t in techs:
            cost_str = f"{t['cost']['wood']} Wood, {t['cost']['food']} Food, {t['cost']['gold']} Gold"
            effects_str = "; ".join(t.get("effects", []))
            text = (
                f"Technology: {t['name']} (tech_type: {t['tech_type']}, source_id: {t['id']}). "
                f"Researched at: {t['required_building']}. Requires Age2: {t['requires_age_2']}. "
                f"Cost: {cost_str}. Effects: {effects_str}. "
                f"Details: {t['description']}"
            )
            chunks.append({
                "source_id": t["id"],
                "category": "technology",
                "title": f"Technology: {t['name']}",
                "text": text,
                "metadata": t
            })

    # 3. Load rules.md (6 structured rule/strategy sections)
    rules_path = KNOWLEDGE_DIR / "rules.md"
    if rules_path.exists():
        md_text = rules_path.read_text(encoding="utf-8")
        pattern = re.compile(r"^##\s+\[(?P<id>[a-z0-9_]+)\]\s+(?P<title>.+)$", re.MULTILINE)
        matches = list(pattern.finditer(md_text))
        for idx, match in enumerate(matches):
            source_id = match.group("id").strip()
            title = match.group("title").strip()
            start = match.end()
            end = matches[idx + 1].start() if idx + 1 < len(matches) else len(md_text)
            body = md_text[start:end].strip()
            clean_body = re.sub(r"\s+", " ", body)
            chunks.append({
                "source_id": source_id,
                "category": "rule_strategy",
                "title": title,
                "text": f"{title} ({source_id}): {clean_body}",
                "metadata": {"section": title}
            })

    return chunks


def build_index() -> Dict[str, Any]:
    INDEX_DIR.mkdir(parents=True, exist_ok=True)
    chunks = load_chunks()
    num_docs = len(chunks)

    doc_freq: Counter = Counter()
    tokenized_docs: List[List[str]] = []

    for chunk in chunks:
        full_text = f"{chunk['source_id']} {chunk['title']} {chunk['text']}"
        tokens = tokenize(full_text)
        tokenized_docs.append(tokens)
        for unique_tok in set(tokens):
            doc_freq[unique_tok] += 1

    idf: Dict[str, float] = {}
    for tok, df in doc_freq.items():
        idf[tok] = round(math.log((1.0 + num_docs) / (1.0 + df)) + 1.0, 6)

    avg_doc_len = sum(len(t) for t in tokenized_docs) / max(1, num_docs)

    for chunk, tokens in zip(chunks, tokenized_docs):
        tf = Counter(tokens)
        chunk["doc_len"] = len(tokens)
        chunk["term_freqs"] = dict(tf)

    index_payload = {
        "version": "1.0.0",
        "num_docs": num_docs,
        "avg_doc_len": round(avg_doc_len, 3),
        "idf": idf,
        "chunks": chunks
    }

    INDEX_FILE.write_text(json.dumps(index_payload, indent=2), encoding="utf-8")
    return index_payload


if __name__ == "__main__":
    idx = build_index()
    print(f"[RAG] Built knowledge index with {idx['num_docs']} chunks at {INDEX_FILE}")
