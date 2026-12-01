"""Offline speech proposal and independent acoustic-coverage audit for Wordline."""
import argparse
import json
import math
import sys
from pathlib import Path

import numpy as np
from faster_whisper import WhisperModel
from faster_whisper.audio import decode_audio
from faster_whisper.vad import VadOptions, get_speech_timestamps


def merge(intervals, tolerance=0.16):
    result = []
    for start, end in sorted(intervals):
        if end <= start:
            continue
        if result and start <= result[-1][1] + tolerance:
            result[-1][1] = max(result[-1][1], end)
        else:
            result.append([start, end])
    return result


def energy_regions(audio, rate=16000):
    frame = rate // 10
    if len(audio) == 0:
        return []
    values = []
    for i in range(0, len(audio), frame):
        chunk = audio[i:i + frame]
        values.append(math.sqrt(float(np.mean(chunk * chunk))) if len(chunk) else 0.0)
    floor = float(np.percentile(values, 20))
    threshold = max(0.004, min(0.025, floor * 2.5))
    ranges = []
    start = None
    for i, value in enumerate(values + [0.0]):
        if value >= threshold and start is None:
            start = i / 10.0
        elif value < threshold and start is not None:
            end = i / 10.0
            if end - start >= 0.2:
                ranges.append((start, end))
            start = None
    return merge(ranges, 0.12)


def uncovered(regions, words, minimum=0.30):
    proposals = []
    covered = merge([(max(0.0, w['start'] - 0.13), w['end'] + 0.13) for w in words], 0.05)
    for start, end in regions:
        remaining = [(start, end)]
        for a, b in covered:
            next_remaining = []
            for x, y in remaining:
                if b <= x or a >= y:
                    next_remaining.append((x, y))
                else:
                    if a > x:
                        next_remaining.append((x, min(a, y)))
                    if b < y:
                        next_remaining.append((max(b, x), y))
            remaining = next_remaining
        proposals.extend((x, y) for x, y in remaining if y - x >= minimum)
    return merge(proposals, 0.10)


def run(args):
    model_path = Path(args.model)
    if not (model_path / 'model.bin').is_file():
        raise RuntimeError('Falta el modelo local de reconocimiento de Wordline.')
    audio = decode_audio(args.input, sampling_rate=16000)
    if len(audio) == 0:
        raise RuntimeError('El audio seleccionado está vacío.')
    model = WhisperModel(str(model_path), device='cpu', compute_type='int8', local_files_only=True, cpu_threads=4)
    segments, info = model.transcribe(
        audio, language=None if args.language == 'auto' else args.language,
        beam_size=5, word_timestamps=True, vad_filter=False,
        condition_on_previous_text=False, hallucination_silence_threshold=1.0)
    words = []
    unaligned = []
    for segment in segments:
        timed = False
        for word in segment.words or []:
            if word.start is None or word.end is None or word.end <= word.start:
                continue
            value = word.word.strip()
            if value:
                words.append({'start': float(word.start), 'end': float(word.end), 'text': value})
                timed = True
        if not timed and segment.text.strip():
            unaligned.append((float(segment.start), float(segment.end)))
    speech = []
    try:
        intervals = get_speech_timestamps(audio, VadOptions(
            threshold=0.35, min_speech_duration_ms=120,
            min_silence_duration_ms=280, speech_pad_ms=100))
        speech = merge([(x['start'] / 16000.0, x['end'] / 16000.0) for x in intervals], 0.1)
    except Exception:
        # The energy audit remains available if the optional voice detector fails.
        speech = []
    reviews = []
    # Whisper may hallucinate over tones or music. Preserve an unconfirmed proposal
    # as review data instead of silently discarding potentially real speech.
    proposed_words = list(words)
    supported = []
    for word in words:
        overlap = sum(max(0.0, min(word['end'], b) - max(word['start'], a)) for a, b in speech)
        if overlap >= min(0.06, (word['end'] - word['start']) * 0.35):
            supported.append(word)
        else:
            label = 'Posible voz' if speech else 'Sonido sin identificar'
            reviews.append({'start': word['start'], 'end': word['end'], 'label': label, 'suggestion': word['text']})
    words = supported
    for start, end in uncovered(speech, proposed_words):
        reviews.append({'start': start, 'end': end, 'label': 'Posible voz'})
    for start, end in uncovered(energy_regions(audio), proposed_words, 0.38):
        if any(a < end and b > start for a, b in speech):
            continue
        reviews.append({'start': start, 'end': end, 'label': 'Sonido sin identificar'})
    for start, end in unaligned:
        if end > start:
            reviews.append({'start': start, 'end': end, 'label': 'Posible voz'})
    grouped = [x for x in reviews if x.get('suggestion')]
    for label in ('Posible voz', 'Sonido sin identificar'):
        for start, end in merge([(x['start'], x['end']) for x in reviews if x['label'] == label and not x.get('suggestion')], 0.15):
            grouped.append({'start': start, 'end': end, 'label': label})
    output = {
        'engine': 'faster-whisper / revisión acústica local',
        'language': info.language,
        'words': words,
        'reviews': sorted(grouped, key=lambda x: x['start']),
    }
    Path(args.output).write_text(json.dumps(output, ensure_ascii=False), encoding='utf-8')


if __name__ == '__main__':
    parser = argparse.ArgumentParser()
    parser.add_argument('--input', required=True)
    parser.add_argument('--output', required=True)
    parser.add_argument('--model', required=True)
    parser.add_argument('--language', default='auto')
    arguments = parser.parse_args()
    try:
        run(arguments)
    except Exception as error:
        print(str(error), file=sys.stderr)
        sys.exit(1)
