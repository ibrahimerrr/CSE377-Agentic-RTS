import json
from typing import Any, Dict, List

from build_index import INDEX_FILE, build_index, tokenize


class KnowledgeRetriever:
    def __init__(self) -> None:
        self._index: Dict[str, Any] = {}
        self.reload()

    def reload(self) -> None:
        if not INDEX_FILE.exists():
            self._index = build_index()
        else:
            try:
                self._index = json.loads(INDEX_FILE.read_text(encoding="utf-8"))
            except Exception:
                self._index = build_index()

    def search(self, query: str, top_k: int = 3) -> List[Dict[str, Any]]:
        if not self._index or "chunks" not in self._index:
            self.reload()

        top_k = max(1, min(int(top_k), 8))
        q_tokens = tokenize(query)
        idf: Dict[str, float] = self._index.get("idf", {})
        avg_dl: float = float(self._index.get("avg_doc_len", 50.0))
        chunks: List[Dict[str, Any]] = self._index.get("chunks", [])

        # BM25 parameters
        k1 = 1.5
        b = 0.75

        scored: List[Dict[str, Any]] = []
        q_lower = query.lower()

        for chunk in chunks:
            tf_map: Dict[str, int] = chunk.get("term_freqs", {})
            dl = float(chunk.get("doc_len", 50.0))
            score = 0.0

            for tok in q_tokens:
                if tok in tf_map:
                    tf = float(tf_map[tok])
                    term_idf = float(idf.get(tok, 1.0))
                    denom = tf + k1 * (1.0 - b + b * (dl / max(1.0, avg_dl)))
                    score += term_idf * ((tf * (k1 + 1.0)) / denom)

            # Domain-specific boost for exact unit/tech/rule mentions
            source_id = chunk["source_id"].lower()
            title_lower = chunk["title"].lower()
            if source_id in q_lower:
                score += 4.5
            for kw in ("cavalry", "spearman", "archer", "swordsman", "knight", "heavyknight", "worker",
                       "age2", "age ii", "fletching", "iron", "scale", "armor", "stable", "barracks",
                       "counter", "north", "gate", "fog", "cost", "population", "resource"):
                if kw in q_lower and kw in chunk["text"].lower():
                    score += 1.25

            scored.append({
                "source_id": chunk["source_id"],
                "category": chunk["category"],
                "title": chunk["title"],
                "score": round(score, 3),
                "text": chunk["text"]
            })

        scored.sort(key=lambda item: item["score"], reverse=True)
        results = [item for item in scored[:top_k] if item["score"] > 0]
        if not results:
            results = scored[:top_k]
        return results


_DEFAULT_RETRIEVER = None


def search_game_knowledge_rag(query: str, top_k: int = 3) -> List[Dict[str, Any]]:
    global _DEFAULT_RETRIEVER
    if _DEFAULT_RETRIEVER is None:
        _DEFAULT_RETRIEVER = KnowledgeRetriever()
    return _DEFAULT_RETRIEVER.search(query=query, top_k=top_k)
