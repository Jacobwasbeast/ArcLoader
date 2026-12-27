#!/usr/bin/env python3
"""Compares the library self-test of a console with the same run on PC."""
import argparse
import re
import sys

LINE = re.compile(r"\blibrarytest\]:? (.*)")


def read(path):
    results, last, finished = {}, None, False
    with open(path, encoding="utf-8", errors="replace") as log:
        for line in log:
            found = LINE.search(line.rstrip("\r\n"))
            if not found:
                continue
            text = found[1]
            if text == "started":
                results, last, finished = {}, None, False
            elif text.startswith("finished "):
                finished = True
            elif text.startswith("try "):
                last = text[4:]
            elif last is not None and text.startswith(last + " = "):
                results[last] = text[len(last) + 3:]
    return results, last, finished


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("pc", help="log of the PC run")
    parser.add_argument("console", help="log of the console run")
    parser.add_argument("--expect", help="file with the differences that are known, as 'name = result' lines")
    options = parser.parse_args()
    pc, _, pc_finished = read(options.pc)
    console, last, finished = read(options.console)
    if not pc_finished:
        sys.exit("The PC run did not finish.")
    known = {}
    if options.expect:
        with open(options.expect, encoding="utf-8") as lines:
            known = dict(line.rstrip("\n").split(" = ", 1) for line in lines if " = " in line)
    matching = 0
    missing = []
    for name, wanted in pc.items():
        got = console.get(name)
        if got == known.get(name, wanted):
            matching += 1
            continue
        if got is None:
            missing.append(name)
        else:
            print(f"{name}\n  PC:      {wanted}\n  console: {got}")
    if missing:
        print("Did not run: " + ", ".join(missing))
    if not finished:
        print(f"The game stopped during: {last}" if last else "The self-test did not start.")
    print(f"{matching} of {len(pc)} calls as expected. Known differences: {len(known)}")
    return 0 if finished and matching == len(pc) else 1


if __name__ == "__main__":
    sys.exit(main())
