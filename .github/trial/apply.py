#!/usr/bin/env python3
"""apply.py <저장소 폴더> <patch 파일>: 메서드 선언의 이름을 바꾸고 그 앞에 고르는 메서드를 넣습니다.
patch 파일은 //@file, //@find, //@nth(없으면 1), //@orig 머리와 넣을 글로 된 토막들입니다. 자리가 꼭 맞지 않으면 1로 끝납니다."""
import os
import sys


def sections(text):
    out = []
    for line in text.split("\n"):
        if line.startswith("//@file "):
            out.append({"file": line[8:].strip(), "nth": 1, "body": []})
        elif line.startswith("//@"):
            key, value = line[3:].split(" ", 1)
            out[-1][key] = int(value) if key == "nth" else value.strip()
        else:
            out[-1]["body"].append(line)
    return out


def main():
    root, patch = sys.argv[1:]
    for s in sections(open(patch, encoding="utf-8").read()):
        path = os.path.join(root, s["file"])
        data = open(path, "rb").read().decode("utf-8")
        newline = "\r\n" if "\r\n" in data else "\n"
        lines = data.replace("\r\n", "\n").split("\n")
        hits = [i for i, line in enumerate(lines) if line.strip().startswith(s["find"])]
        # 두 번째를 고르는 자리(nth 2)에서는 맞는 줄이 꼭 둘이어야 합니다.
        if len(hits) != s["nth"]:
            sys.exit("자리가 맞지 않음: %s (%d번 나옴)" % (s["file"], len(hits)))
        at = hits[-1]
        lines[at] = lines[at].replace(s["find"], s["orig"], 1)
        lines[at:at] = s["body"]
        open(path, "wb").write(newline.join(lines).encode("utf-8"))


main()
