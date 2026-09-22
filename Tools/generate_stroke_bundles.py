#!/usr/bin/env python3
import json
from pathlib import Path

PROJECT = Path(__file__).resolve().parents[1]
SOURCE = PROJECT / "Assets/Data/Strokes/Source/makemeahanzi/graphics.txt"
ARTICLE_DIR = PROJECT / "Assets/Data/Articles/Json"
OUTPUT_DIR = PROJECT / "Assets/Resources/ArticlePackages"


def is_hanzi(character: str) -> bool:
    return len(character) == 1 and (
        "\u3400" <= character <= "\u9fff" or "\uf900" <= character <= "\ufaff"
    )


def read_graphics() -> dict[str, dict]:
    records = {}
    with SOURCE.open("r", encoding="utf-8") as handle:
        for line in handle:
            line = line.strip()
            if not line:
                continue
            try:
                record = json.loads(line)
            except json.JSONDecodeError:
                continue
            character = record.get("character", "")
            if is_hanzi(character):
                records[character] = record
    return records


def article_characters(document: dict) -> list[str]:
    characters = set()
    for unit in document.get("contentUnits", []):
        for character in unit.get("text", ""):
            if is_hanzi(character):
                characters.add(character)
    return sorted(characters)


def convert(record: dict) -> dict:
    strokes = []
    for index, median in enumerate(record.get("medians", [])):
        points = []
        for point in median:
            if len(point) >= 2:
                points.append({"x": float(point[0]), "y": float(point[1])})
        strokes.append({"strokeIndex": index, "points": points})
    return {
        "character": record["character"],
        "coordinateSize": 1024,
        "strokes": strokes,
    }


def main() -> None:
    records = read_graphics()
    OUTPUT_DIR.mkdir(parents=True, exist_ok=True)
    summary = {"articles": {}, "source": "Make Me a Hanzi graphics.txt", "coordinateSize": 1024}

    for article_path in sorted(ARTICLE_DIR.glob("*.json")):
        document = json.loads(article_path.read_text(encoding="utf-8"))
        article_id = document.get("articleId", article_path.stem).strip()
        characters = article_characters(document)
        available = [convert(records[character]) for character in characters if character in records]
        missing = [character for character in characters if character not in records]
        article_dir = OUTPUT_DIR / article_id
        article_dir.mkdir(parents=True, exist_ok=True)
        strokes_document = {
            "articleId": article_id,
            "coordinateSize": 1024,
            "characters": available,
        }
        (article_dir / "strokes.json").write_text(
            json.dumps(strokes_document, ensure_ascii=False, separators=(",", ":")),
            encoding="utf-8",
        )
        manifest = {
            "articleId": article_id,
            "contentVersion": document.get("contentVersion", 1),
            "strokeDataVersion": 1,
            "characterCount": len(available),
            "missingCharacters": missing,
            "articleFile": "article.json",
            "strokesFile": "strokes.json",
        }
        (article_dir / "manifest.json").write_text(
            json.dumps(manifest, ensure_ascii=False, indent=2), encoding="utf-8"
        )
        summary["articles"][article_id] = {
            "characterCount": len(available),
            "missingCharacters": missing,
        }

    (OUTPUT_DIR / "manifest.json").write_text(
        json.dumps(summary, ensure_ascii=False, indent=2), encoding="utf-8"
    )
    print(json.dumps(summary, ensure_ascii=False, indent=2))


if __name__ == "__main__":
    main()
