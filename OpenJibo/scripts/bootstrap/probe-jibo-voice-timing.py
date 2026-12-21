#!/usr/bin/env python3
"""Compare stock Jibo TTS token timing without playing sound."""

import argparse
import json
import math
from urllib.error import HTTPError, URLError
from urllib.request import Request, urlopen


SAMPLE = "I am glad we get to spend time together today."
STYLES = ("neutral", "enthusiastic", "sheepish")


def timing(endpoint, voice, prompt):
    payload = {"prompt": prompt, "locale": "en-us", "voice": voice, "mode": "ssml"}
    request = Request(
        endpoint, data=json.dumps(payload).encode("utf-8"),
        headers={"Content-Type": "application/json"}, method="POST",
    )
    with urlopen(request, timeout=8) as response:
        result = json.load(response)
    if not isinstance(result, dict) or result.get("Status") == "ERROR":
        raise ValueError("TTS service reported an error")

    tokens = result["tokentimes"]["tokens"]
    if not tokens:
        raise ValueError("TTS service returned no tokens")
    timings = []
    for token in tokens:
        start, end = float(token["start"]), float(token["end"])
        if not (math.isfinite(start) and math.isfinite(end) and 0 <= start <= end):
            raise ValueError("TTS service returned invalid token times")
        timings.append((token["name"], start, end))
    return timings


def compare(endpoint, selectors):
    plain = f"<speak>{SAMPLE}</speak>"
    baseline = timing(endpoint, "griffin", plain)
    styles = {}
    for style in STYLES:
        prompt = f"<speak><style set='{style}'>{SAMPLE}</style></speak>"
        styles[style] = summarize(timing(endpoint, "griffin", prompt), baseline)

    comparisons = {}
    for voice in selectors:
        try:
            comparisons[voice] = summarize(timing(endpoint, voice, plain), baseline)
        except HTTPError as error:
            comparisons[voice] = {"httpStatus": error.code}
        except (KeyError, TypeError, ValueError):
            comparisons[voice] = {"error": "No usable token timings"}

    return {
        "griffin": summarize(baseline, baseline),
        "griffinRepeat": summarize(timing(endpoint, "griffin", plain), baseline),
        "styles": styles,
        "selectors": comparisons,
    }


def summarize(tokens, baseline):
    return {
        "tokens": len(tokens),
        "endSeconds": round(max(token[2] for token in tokens), 3),
        "matchesGriffinTiming": tokens == baseline,
    }


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--port", type=int, default=8089, help="local TTS port or local tunnel port")
    parser.add_argument("--selector", action="append", default=[], help="optional voice selector to compare")
    args = parser.parse_args()
    if not 1 <= args.port <= 65535:
        parser.error("--port must be between 1 and 65535")
    endpoint = f"http://127.0.0.1:{args.port}/tts_token_times"
    try:
        report = compare(endpoint, args.selector)
    except (URLError, TimeoutError, KeyError, TypeError, ValueError) as error:
        parser.exit(2, f"Could not complete timing probe ({type(error).__name__}).\n")
    print(json.dumps(report, indent=2))


if __name__ == "__main__":
    main()
