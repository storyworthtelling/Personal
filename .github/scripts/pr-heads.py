#!/usr/bin/env python3
"""Which Android heads a pull request has to compile (pr-build-check.yml).

A head is compiled on main and nowhere before it, so a mistake that tests cannot see (a missing using, a binding that
moved) used to pass every pull request check and fail after the merge. This names the heads a change reaches.

The path rules are not written down here. Each head's own workflow already says which folders its build reads, in the
`paths:` list under `on: push:`, and that list is held complete by Updates.Tests/CiHygieneTests, so this reads it rather
than keeping a second copy that could drift. Patterns follow GitHub's: `dir/**` is everything under dir, `*` stops at a
slash, a later pattern overrides an earlier one and `!pattern` excludes.

Three things sit in no head's filter and reach every head, so they select all of them: the central package versions and
the SDK pin (a transitive pin once left a package out of four heads' graphs and the apps died on open), the shared
actions and scripts a build runs through, and this check itself.

Usage: pr-heads.py --changed <file listing one changed path per line> [--root <repository root>]
Prints {"include": [{"head", "workload", "projects", "gmbridge"}, ...]}, one entry per head to compile.
"""
import argparse
import json
import os
import re
import sys

# One entry per head workflow. `projects` are what its build job publishes, `workload` the one it installs, and
# `gmbridge` marks the head whose binding needs the Go bridge built first (build-post.yml). A new Android head is a line
# here; RepoGuards.Tests/PullRequestBuildCheckTests fails while a head in the repository has none.
HEADS = [
    {"head": "flyleaf", "workflow": "build-flyleaf.yml", "workload": "android",
     "projects": ["FocusPhone/Flyleaf.Android/Flyleaf.Android.csproj", "FocusPhone/Score.Android/Score.Android.csproj"]},
    {"head": "post", "workflow": "build-post.yml", "workload": "android", "gmbridge": True,
     "projects": ["FocusPhone/Post.Android/Post.Android.csproj"]},
    {"head": "plate", "workflow": "build-plate.yml", "workload": "android",
     "projects": ["FocusPhone/Plate.Android/Plate.Android.csproj"]},
    {"head": "pulp", "workflow": "build-pulp.yml", "workload": "android",
     "projects": ["Pulp/Pulp.Android/Pulp.Android.csproj"]},
    {"head": "hardcover", "workflow": "build-hardcover.yml", "workload": "android",
     "projects": ["Hardcover/Hardcover.Android/Hardcover.Android.csproj"]},
    {"head": "constitution", "workflow": "build-constitution.yml", "workload": "android",
     "projects": ["Constitution/Constitution.Android/Constitution.Android.csproj"]},
    {"head": "binding", "workflow": "build-binding.yml", "workload": "android",
     "projects": ["Binding/Binding.Android/Binding.Android.csproj"]},
    {"head": "index", "workflow": "build-index.yml", "workload": "maui-android",
     "projects": ["Ledger/Ledger.Android/Ledger.Android.csproj"]},
    {"head": "folio", "workflow": "build-storyboarder.yml", "workload": "maui-android",
     "projects": ["Storyboarder/Folio.Android/Folio.Android.csproj"]},
    {"head": "foreword", "workflow": "build-android.yml", "workload": "maui-android",
     "projects": ["Foreword/Foreword.Android/Foreword.Android.csproj"]},
    {"head": "watch", "workflow": "build-watch.yml", "workload": "android",
     "projects": ["Watch/Point.Installer/Point.Installer.csproj", "Watch/Dash.Wear/Dash.Wear.csproj",
                  "Watch/Wave.Wear/Wave.Wear.csproj", "Watch/Beat.Wear/Beat.Wear.csproj"]},
]

# Reach every head: not in any head's own filter, or the machinery that runs them all.
EVERY_HEAD = [
    "Directory.Packages.props", "Directory.Build.props", "Directory.Build.targets", "global.json", "nuget.config",
    ".github/actions/**", ".github/scripts/pr-heads.py", ".github/scripts/check-dependency-graph.py",
    ".github/workflows/pr-build-check.yml",
]


def regex(pattern):
    out, i = "", 0
    while i < len(pattern):
        if pattern.startswith("**", i):
            out += ".*"
            i += 2
        elif pattern[i] == "*":
            out += "[^/]*"
            i += 1
        elif pattern[i] == "?":
            out += "[^/]"
            i += 1
        else:
            out += re.escape(pattern[i])
            i += 1
    return re.compile("^" + out + "$")


def matches(patterns, path):
    """GitHub's rule: the last pattern that matches decides, and a '!' pattern says no."""
    chosen = False
    for pattern in patterns:
        negated = pattern.startswith("!")
        if regex(pattern[1:] if negated else pattern).match(path):
            chosen = not negated
    return chosen


def push_paths(workflow_text):
    """The `paths:` list under `on: push:` of a workflow, comments and blank lines skipped."""
    lines = workflow_text.splitlines()
    start = next((i for i, line in enumerate(lines) if re.match(r"^\s{4}paths:\s*$", line)), None)
    if start is None:
        return []
    paths = []
    for line in lines[start + 1:]:
        stripped = line.strip()
        if not stripped or stripped.startswith("#"):
            continue
        item = re.match(r"^\s{6}-\s+['\"]?(.+?)['\"]?\s*(#.*)?$", line)
        if not item:
            break
        paths.append(item.group(1))
    return paths


def choose(root, changed):
    everything = any(matches(EVERY_HEAD, path) for path in changed)
    chosen = []
    for head in HEADS:
        with open(os.path.join(root, ".github", "workflows", head["workflow"]), encoding="utf-8") as handle:
            filters = push_paths(handle.read())
        if not filters:
            raise SystemExit(f"{head['workflow']} has no paths filter under on: push:; {head['head']} cannot be placed")
        if everything or any(matches(filters, path) for path in changed):
            chosen.append({
                "head": head["head"],
                "workload": head["workload"],
                "projects": " ".join(head["projects"]),
                "gmbridge": bool(head.get("gmbridge")),
            })
    return chosen


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--changed", required=True)
    parser.add_argument("--root", default=os.getcwd())
    args = parser.parse_args()

    with open(args.changed, encoding="utf-8") as handle:
        changed = [line.strip() for line in handle if line.strip()]

    json.dump({"include": choose(args.root, changed)}, sys.stdout)
    sys.stdout.write("\n")


if __name__ == "__main__":
    main()
