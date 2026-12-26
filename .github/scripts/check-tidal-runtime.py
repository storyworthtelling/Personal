#!/usr/bin/env python3
"""Fails if TIDAL's player, as packaged in Score's APK, would call a class or member the APK doesn't hold.

An .aar carries no dependencies, and a project that packages one is told nothing about what is missing: the APK
builds, installs, and the player dies the first time it reaches the gap. Score shipped that way from the first TIDAL
build to 26 Dec 2026 (Dagger, then Gson, then Retrofit, HLS, DASH and TIDAL's own tidalapi), each gap found only
after the one before it was filled. A Media3 newer than the one TIDAL compiled against fails the same way: the
class is there, the constructor or the overridden method is not.

It starts at com.tidal.sdk.player.Player and follows every class in the committed Jars (TIDAL's own, and the few libraries NuGet doesn't carry). Every other class they
name must be in the APK's dex files with the members they use, and every abstract method they inherit from a library
must be implemented.

Usage: check-tidal-runtime.py <Score's apk> <Codex.Tidal.Binding/Jars>
Held by RepoGuards.Tests/TidalRuntimeCheckTests.
"""
import io
import pathlib
import struct
import sys
import zipfile

ROOT = "com/tidal/sdk/player/Player"
TIDAL = "com/tidal/"
PLATFORM = ("java/", "javax/", "android/", "dalvik/", "org/json/", "org/w3c/", "org/xml/")
NOT_PLATFORM = ("javax/inject/", "javax/annotation/")
ABSTRACT = 0x400

# Classes TIDAL's player can do without, each with the reason.
OPTIONAL = {
    # TrueTimeWrapper calls it inside a catch of Throwable and falls back to the phone's clock.
    "com/instacart/library/truetime/TrueTime",
}


def is_platform(name):
    return name.startswith(PLATFORM) and not name.startswith(NOT_PLATFORM)


def inner(descriptor):
    """The class a descriptor or an array type names, or None for a primitive."""
    name = descriptor.lstrip("[")
    if name.startswith("L") and name.endswith(";"):
        return name[1:-1]
    return None if descriptor.startswith("[") or len(name) == 1 else name


class Dex:
    """The classes a dex file defines: superclass, interfaces, members with their access flags, whether abstract."""

    def __init__(self, data):
        self.data = data
        header = struct.unpack_from("<12I", data, 56)
        self.strings, self.types, self.protos = header[1], header[3], header[5]
        self.fields, self.methods = header[7], header[9]
        self.class_count, self.classes = header[10], header[11]

    def u32(self, offset):
        return struct.unpack_from("<I", self.data, offset)[0]

    def u16(self, offset):
        return struct.unpack_from("<H", self.data, offset)[0]

    def leb(self, offset):
        result = shift = 0
        while True:
            byte = self.data[offset]
            offset += 1
            result |= (byte & 0x7F) << shift
            shift += 7
            if byte < 0x80:
                return result, offset

    def string(self, index):
        _, start = self.leb(self.u32(self.strings + 4 * index))
        return self.data[start:self.data.index(0, start)].decode("utf-8", "replace")

    def type(self, index):
        return self.string(self.u32(self.types + 4 * index))

    def type_list(self, offset):
        return [self.type(self.u16(offset + 4 + 2 * i)) for i in range(self.u32(offset))] if offset else []

    def method(self, index):
        base = self.methods + 8 * index
        proto = self.protos + 12 * self.u16(base + 2)
        parameters = "".join(self.type_list(self.u32(proto + 8)))
        return f"{self.string(self.u32(base + 4))}({parameters}){self.type(self.u32(proto + 4))}"

    def field(self, index):
        base = self.fields + 8 * index
        return f"{self.string(self.u32(base + 4))}:{self.type(self.u16(base + 2))}"

    def read(self):
        for i in range(self.class_count):
            base = self.classes + 32 * i
            superclass = self.u32(base + 8)
            parents = [] if superclass == 0xFFFFFFFF else [inner(self.type(superclass))]
            parents += [inner(name) for name in self.type_list(self.u32(base + 12))]
            members = {}
            offset = self.u32(base + 24)
            if offset:
                counts = []
                for _ in range(4):
                    count, offset = self.leb(offset)
                    counts.append(count)
                for group, count in enumerate(counts):
                    index = 0
                    for _ in range(count):
                        step, offset = self.leb(offset)
                        index += step
                        flags, offset = self.leb(offset)
                        if group >= 2:
                            _, offset = self.leb(offset)
                        members[self.method(index) if group >= 2 else self.field(index)] = flags
            yield inner(self.type(self.u32(base))), parents, members, bool(self.u32(base + 4) & ABSTRACT)


def references(data):
    """A .class file's own name, the classes it names, and the members it uses as (class, member)."""
    count = struct.unpack_from(">H", data, 8)[0]
    pool, offset, i = [None] * count, 10, 1
    while i < count:
        tag = data[offset]
        if tag == 1:
            length = struct.unpack_from(">H", data, offset + 1)[0]
            pool[i] = (tag, data[offset + 3:offset + 3 + length].decode("utf-8", "replace"))
            offset += 3 + length
        elif tag in (7, 8, 16, 19, 20):
            pool[i] = (tag, struct.unpack_from(">H", data, offset + 1)[0])
            offset += 3
        elif tag == 15:
            offset += 4
        elif tag in (5, 6):
            offset += 9
            i += 1
        else:
            pool[i] = (tag, *struct.unpack_from(">HH", data, offset + 1))
            offset += 5
        i += 1

    def text(index):
        return pool[index][1]

    classes, members = set(), set()
    for entry in filter(None, pool):
        if entry[0] == 7:
            classes.add(inner(text(entry[1])))
        elif entry[0] in (9, 10, 11):
            owner = text(pool[entry[1]][1])
            name, descriptor = text(pool[entry[2]][1]), text(pool[entry[2]][2])
            if not owner.startswith("["):
                members.add((owner, f"{name}:{descriptor}" if entry[0] == 9 else name + descriptor))
    this = text(pool[struct.unpack_from(">H", data, offset + 2)[0]][1])
    return this, classes - {None}, members


def class_files(jars):
    for path in sorted(jars.iterdir()):
        if path.suffix not in (".aar", ".jar"):
            continue
        archive = zipfile.ZipFile(path)
        if path.suffix == ".aar":
            archive = zipfile.ZipFile(io.BytesIO(archive.read("classes.jar")))
        for name in archive.namelist():
            if name.endswith(".class") and not name.startswith("META-INF/"):
                yield archive.read(name)


def find(packaged, owner, member):
    """Whether owner or anything it inherits from has the member. None: it may be the platform's."""
    waiting, seen, platform = [owner], set(), False
    while waiting:
        name = waiting.pop()
        if name in seen:
            continue
        seen.add(name)
        if name in packaged:
            parents, members, _ = packaged[name]
            if member in members:
                return True
            waiting += parents
        elif is_platform(name) and name != "java/lang/Object":
            platform = True
        elif name == "java/lang/Object" and member.split("(")[0] in OBJECT:
            return True
    return None if platform else False


OBJECT = {"<init>", "equals", "hashCode", "toString", "getClass", "notify", "notifyAll", "wait", "clone", "finalize"}


def unimplemented(packaged, name):
    """Abstract methods a concrete TIDAL class inherits from a library and nothing in its line implements."""
    if packaged[name][2]:
        return []
    waiting, seen, done, owed = [name], set(), set(), {}
    while waiting:
        current = waiting.pop()
        if current in seen or current not in packaged:
            continue
        seen.add(current)
        parents, members, _ = packaged[current]
        for member, flags in members.items():
            if "(" not in member:
                continue
            if not flags & ABSTRACT:
                done.add(member)
            elif not current.startswith((TIDAL, "kotlin")):
                owed[member] = current
        waiting += parents
    return sorted((owner, member) for member, owner in owed.items() if member not in done and member.split("(")[0] not in OBJECT)


def problems(packaged, tidal):
    if ROOT not in tidal:
        return [f"{ROOT} isn't in the jars"]
    found, waiting, reached = {}, [ROOT], {ROOT}
    while waiting:
        name = waiting.pop()
        classes, members = tidal[name]
        for other in classes:
            if other in tidal:
                if other not in reached:
                    reached.add(other)
                    waiting.append(other)
            elif other not in packaged and other not in OPTIONAL and not is_platform(other):
                found.setdefault(f"no class {other}", name)
        if name not in packaged:
            found.setdefault(f"no class {name}", name)
            continue
        for owner, member in members:
            # A constructor is never inherited, so a missing one is missing even under a platform class.
            if owner in packaged and (
                    find(packaged, owner, member) is False
                    or ("<init>" in member and member not in packaged[owner][1])):
                found.setdefault(f"no member {owner}.{member}", name)
        for owner, member in unimplemented(packaged, name):
            found.setdefault(f"{name} doesn't implement {owner}.{member}", name)
    return [f"{what} (asked for by {who})" for what, who in sorted(found.items())]


def main(arguments):
    if len(arguments) != 2:
        print(__doc__)
        return 2
    packaged = {}
    with zipfile.ZipFile(arguments[0]) as apk:
        for entry in apk.namelist():
            if entry.endswith(".dex") and "/" not in entry:
                for name, *rest in Dex(apk.read(entry)).read():
                    packaged[name] = rest
    tidal = {}
    for data in class_files(pathlib.Path(arguments[1])):
        name, classes, members = references(data)
        tidal[name] = (classes, members)
    wrong = problems(packaged, tidal)
    for line in wrong:
        print(f"FAIL: {line}")
    print(f"TIDAL's player against {len(packaged)} packaged classes: {len(wrong)} missing.")
    return 1 if wrong else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
