"""Measure Wordline words against a manually checked word-timed TXT reference."""
import argparse
import json
import re
import statistics
import unicodedata
from pathlib import Path


def tokens(value):
    normalized = unicodedata.normalize('NFKC', value).casefold()
    return re.findall(r"[^\W_]+(?:['’][^\W_]+)?", normalized, re.UNICODE)


def reference(path):
    words = []
    for number, line in enumerate(Path(path).read_text(encoding='utf-8-sig').splitlines(), 1):
        match = re.match(r'^\s*(\d+(?:\.\d+)?)\s+(\d+(?:\.\d+)?)\s+(.+?)\s*$', line)
        if not match:
            if not line.strip() or line.startswith(('UNIDAD:', 'FORMATO:')):
                continue
            raise ValueError(f'La línea {number} debe ser «inicio fin palabra».')
        start, end = float(match[1]), float(match[2])
        if end <= start:
            raise ValueError(f'Tiempo inválido en la línea {number}.')
        if match[3].startswith('['):
            continue
        for token in tokens(match[3]):
            words.append({'start': start, 'end': end, 'text': token})
    if not words:
        raise ValueError('La referencia no contiene palabras temporizadas.')
    return words


def aligned(reference_words, predicted_words):
    a, b = [x['text'] for x in reference_words], [x['text'] for x in predicted_words]
    previous = [(0, 0, 0, 0)] + [(j, 0, 0, j) for j in range(1, len(b) + 1)]
    for i in range(1, len(a) + 1):
        row = [(i, 0, i, 0)]
        for j in range(1, len(b) + 1):
            substitution = 0 if a[i - 1] == b[j - 1] else 1
            candidates = [
                (previous[j - 1][0] + substitution, previous[j - 1][1] + substitution, previous[j - 1][2], previous[j - 1][3]),
                (previous[j][0] + 1, previous[j][1], previous[j][2] + 1, previous[j][3]),
                (row[j - 1][0] + 1, row[j - 1][1], row[j - 1][2], row[j - 1][3] + 1),
            ]
            row.append(min(candidates))
        previous = row
    return previous[-1]


def overlap(item, regions):
    span = item['end'] - item['start']
    return any(max(0, min(item['end'], x['end']) - max(item['start'], x['start'])) >= min(.05, span * .3) for x in regions)


def report(prediction, truth):
    proposed = []
    for word in prediction['words']:
        for token in tokens(word['text']):
            proposed.append({'start': word['start'], 'end': word['end'], 'text': token})
    reviews = prediction['reviews']
    distance, substitutions, deletions, insertions = aligned(truth, proposed)
    covered = sum(overlap(word, prediction['words']) for word in truth)
    flagged = sum(not overlap(word, prediction['words']) and overlap(word, reviews) for word in truth)
    used = set()
    boundary_errors = []
    for reference_word in truth:
        candidates = [(abs((item['start'] + item['end']) / 2 - (reference_word['start'] + reference_word['end']) / 2), index, item)
                      for index, item in enumerate(proposed) if index not in used and item['text'] == reference_word['text']]
        if not candidates:
            continue
        time_distance, index, item = min(candidates)
        if time_distance > 1:
            continue
        used.add(index)
        boundary_errors.extend((abs(item['start'] - reference_word['start']), abs(item['end'] - reference_word['end'])))
    return {
        'reference_words': len(truth), 'proposed_words': len(proposed),
        'word_error_rate': round(distance / len(truth), 4),
        'substitutions': substitutions, 'deletions': deletions, 'insertions': insertions,
        'reference_words_with_text': covered,
        'reference_words_flagged_for_review': flagged,
        'reference_words_uncovered': len(truth) - covered - flagged,
        'review_spans': len(reviews),
        'median_boundary_error_ms': round(statistics.median(boundary_errors) * 1000) if boundary_errors else None,
        'timing_matched_words': len(boundary_errors) // 2,
        'note': 'La cobertura usa solapamiento temporal; revisa manualmente los casos marcados y las falsas alarmas.',
    }


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument('--prediction', required=True)
    parser.add_argument('--reference', required=True)
    args = parser.parse_args()
    result = report(json.loads(Path(args.prediction).read_text(encoding='utf-8')), reference(args.reference))
    print(json.dumps(result, ensure_ascii=False, indent=2))


if __name__ == '__main__':
    main()
