#!/usr/bin/env python3
"""Fail when the BroAudio version disagrees between package.json and BroVersion.CodeBaseVersion.

Both must be bumped together for a release: package.json is what UPM reads, CodeBaseVersion is what the Editor
upgrader and PackageExporter use.
"""
import json
import re
import sys

PACKAGE_JSON = "Assets/BroAudio/package.json"
BRO_VERSION = "Assets/BroAudio/Editor/Utility/BroVersion.cs"


def main():
    with open(PACKAGE_JSON, encoding="utf-8-sig") as f:
        package_version = json.load(f)["version"]
    with open(BRO_VERSION, encoding="utf-8-sig") as f:
        match = re.search(r'CodeBaseVersion\s*=\s*"([^"]+)"', f.read())
    if not match:
        print(f"::error file={BRO_VERSION}::CodeBaseVersion not found")
        return 1
    code_version = match.group(1)
    if package_version != code_version:
        print(f"::error file={BRO_VERSION}::BroVersion.CodeBaseVersion is {code_version} but {PACKAGE_JSON} says "
              f"{package_version}. Bump both together.")
        return 1
    print(f"BroAudio version {code_version} matches in {PACKAGE_JSON} and {BRO_VERSION}.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
