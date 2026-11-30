#!/usr/bin/env python3
"""Generates the demo piano scores in samples/.

Both pieces are public-domain melodies; these two-hand piano settings were written for this project.
Run: python3 scripts/generate_samples.py
"""
from pathlib import Path

STEPS = {"C": 0, "D": 2, "E": 4, "F": 5, "G": 7, "A": 9, "B": 11}
TYPES = {1: "eighth", 2: "quarter", 3: ("quarter", 1), 4: "half", 6: ("half", 1), 8: "whole"}  # in eighths


def pitch_xml(name):
    step, rest = name[0], name[1:]
    alter = 0
    while rest and rest[0] in "#b":
        alter += 1 if rest[0] == "#" else -1
        rest = rest[1:]
    alter_xml = f"<alter>{alter}</alter>" if alter else ""
    return f"<pitch><step>{step}</step>{alter_xml}<octave>{rest}</octave></pitch>"


def note_xml(names, eighths, voice, staff):
    kind = TYPES[eighths]
    type_name, dots = (kind, 0) if isinstance(kind, str) else kind
    out = []
    for i, name in enumerate(names):
        chord = "<chord/>" if i else ""
        body = "<rest/>" if name == "r" else pitch_xml(name)
        out.append(
            f"<note>{chord}{body}<duration>{eighths}</duration><voice>{voice}</voice>"
            f"<type>{type_name}</type>{'<dot/>' * dots}<staff>{staff}</staff></note>"
        )
    return "".join(out)


def score(title, fifths, beats, measures_rh, measures_lh, tempo):
    measure_len = beats * 2
    parts = []
    for i, (rh, lh) in enumerate(zip(measures_rh, measures_lh)):
        xml = [f'<measure number="{i + 1}">']
        if i == 0:
            xml.append(
                "<attributes><divisions>2</divisions>"
                f"<key><fifths>{fifths}</fifths></key><time><beats>{beats}</beats><beat-type>4</beat-type></time>"
                "<staves>2</staves><clef number=\"1\"><sign>G</sign><line>2</line></clef>"
                "<clef number=\"2\"><sign>F</sign><line>4</line></clef></attributes>"
                f'<direction placement="above"><direction-type><metronome><beat-unit>quarter</beat-unit>'
                f"<per-minute>{tempo}</per-minute></metronome></direction-type><sound tempo=\"{tempo}\"/></direction>"
            )
        for names, length in rh:
            xml.append(note_xml(names, length, 1, 1))
        assert sum(l for _, l in rh) == measure_len, (title, i, "rh")
        xml.append(f"<backup><duration>{measure_len}</duration></backup>")
        for names, length in lh:
            xml.append(note_xml(names, length, 5, 2))
        assert sum(l for _, l in lh) == measure_len, (title, i, "lh")
        if i == len(measures_rh) - 1:
            xml.append('<barline location="right"><bar-style>light-heavy</bar-style></barline>')
        xml.append("</measure>")
        parts.append("".join(xml))
    return (
        '<?xml version="1.0" encoding="UTF-8"?>\n'
        '<!DOCTYPE score-partwise PUBLIC "-//Recordare//DTD MusicXML 4.0 Partwise//EN" '
        '"http://www.musicxml.org/dtds/partwise.dtd">\n'
        f'<score-partwise version="4.0"><work><work-title>{title}</work-title></work>'
        '<part-list><score-part id="P1"><part-name>Piano</part-name></score-part></part-list>'
        f'<part id="P1">{"".join(parts)}</part></score-partwise>\n'
    )


def q(*n):
    return (list(n), 2)


def e(*n):
    return (list(n), 1)


def h(*n):
    return (list(n), 4)


def hd(*n):
    return (list(n), 6)


def qd(*n):
    return (list(n), 3)


C = ("C3", "E3", "G3")
G = ("B2", "D3", "G3")
G7 = ("G2", "D3", "F3")

ode_rh = [
    [q("E4"), q("E4"), q("F4"), q("G4")],
    [q("G4"), q("F4"), q("E4"), q("D4")],
    [q("C4"), q("C4"), q("D4"), q("E4")],
    [qd("E4"), e("D4"), h("D4")],
    [q("E4"), q("E4"), q("F4"), q("G4")],
    [q("G4"), q("F4"), q("E4"), q("D4")],
    [q("C4"), q("C4"), q("D4"), q("E4")],
    [qd("D4"), e("C4"), h("C4")],
]
ode_lh = [
    [h(*C), h(*C)],
    [h(*G), h(*C)],
    [h(*C), h(*G)],
    [h(*C), h(*G)],
    [h(*C), h(*C)],
    [h(*G), h(*C)],
    [h(*C), h(*G)],
    [h(*G7), h(*C)],
]

minuet_rh = [
    [q("D5"), e("G4"), e("A4"), e("B4"), e("C5")],
    [q("D5"), q("G4"), q("G4")],
    [q("E5"), e("C5"), e("D5"), e("E5"), e("F#5")],
    [q("G5"), q("G4"), q("G4")],
    [q("C5"), e("D5"), e("C5"), e("B4"), e("A4")],
    [q("B4"), e("C5"), e("B4"), e("A4"), e("G4")],
    [q("F#4"), e("G4"), e("A4"), e("B4"), e("G4")],
    [hd("A4")],
]
minuet_lh = [
    [h("G3", "B3", "D4"), q("A3")],
    [hd("B3")],
    [hd("C4")],
    [hd("B3")],
    [hd("A3")],
    [hd("G3")],
    [h("D4"), q("B3")],
    [q("C4"), q("B3"), q("A3")],
]

root = Path(__file__).resolve().parent.parent / "samples"
root.mkdir(exist_ok=True)
(root / "ode-to-joy-piano.musicxml").write_text(score("Ode to Joy", 0, 4, ode_rh, ode_lh, 96))
(root / "minuet-in-g-piano.musicxml").write_text(score("Minuet in G", 1, 3, minuet_rh, minuet_lh, 110))
print("wrote", sorted(p.name for p in root.glob("*.musicxml")))
