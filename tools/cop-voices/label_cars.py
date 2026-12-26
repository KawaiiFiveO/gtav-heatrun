"""Label the police voice files that name a car, from their text by speech recognition.

usage: label_cars.py <text_dir> <car_names.csv> <out.csv>

text_dir has TSV files by kind of voice file: file, seconds, and text. Files of a kind go through the cars in the same order over
and over, so a file whose text names no car gets the one that comes between its neighbors' cars elsewhere. Prints files named by the
order, left with no name, or with one that doesn't fit the order.
"""
import csv
import re
import sys
from collections import Counter
from pathlib import Path

KINDS = ["vPURSUIT_START_VL_VEHICLE", "vPURSUIT_START_VEHICLE", "vCONTROL_PURSUIT_START_VL_VEHICLE", "vCONTROL_PURSUIT_START_VL_VEHICLE_NIGHT", "vREQUEST_SURRENDER_MAKE"]
MAKES = KINDS[-1]
# What recognition makes of names, aside from the names themselves; more exact ones are first.
HEARD = [
    # In one file each
    ("Alfa Romeo Giulia QV", r"giulia|julia"), ("Aston Martin DB5", r"db ?-?5\b"), ("Chevrolet C-10", r"\bc-?10"), ("Ferrari FXX K Evo", r"fxx"), ("Koenigsegg Regera", r"regera|zegreg"),
    ("Land Rover Defender", r"defender"), ("Range Rover Sport", r"range rover sport"), ("Lotus Exige S", r"exige|xc jess"), ("McLaren 600LT", r"600 ?lt"), ("Mercedes C63 AMG", r"c63"),
    ("Pagani Huayra", r"huayra"), ("Volvo Amazon P130", r"amazon"),
    ("'90s Honda NSX", r"90'?s,? honda|90'?s nsx|honda nsx"), ("Acura NSX", r"(acura|accura\w*|inaccurate|accurate) nsx"), ("Acura RSX-S", r"rs ?/?-?x"),
    ("Alfa Romeo sedan", r"alfa romeo se"), ("classic Aston Martin", r"classic aston"), ("Aston Martin DB11", r"db ?-?11"), ("Aston Martin Vulcan", r"vulcan"),
    ("Audi R8", r"\br8"), ("Audi S5", r"\bs5"), ("BMW i8", r"bmw (i ?-?8|y ?-?8|ya\b|ia\b|why)"), ("BMW X6", r"bmw x-?6"), ("BMW Z4", r"bmw (z|c)-?4"),
    ("BMW M2", r"bmw m-?2"), ("BMW M3", r"bmw m-?3"), ("BMW M4", r"bmw m-?4"), ("BMW M5", r"bmw m-?5"), ("Buick Grand National", r"grand national"),
    ("Chevrolet Bel Air", r"bel ?-?air"), ("old Camaro", r"old (chevrolet |chevy )?camaro"), ("Chevrolet Camaro", r"camaro"), ("Chevrolet Colorado", r"colorado"),
    ("Chevrolet Corvette", r"corvette"), ("classic Chevrolet pickup", r"pick-?up"), ("classic Charger", r"charger"), ("Dodge Challenger", r"challenger"), ("Dodge Viper", r"viper"),
    ("Ferrari race car", r"ferrari race"), ("LaFerrari", r"la ?-?ferrari|(left|luft|le|love|lof) ?ferrari"), ("Ferrari 458 Spider", r"458 sp[iy]der"), ("Ferrari 458", r"458"),
    ("Ferrari 488", r"488"), ("Ferrari F40", r"f-?40"), ("Ferrari Testarossa", r"ferrari t[ea]s"), ("Ford Focus", r"focus"), ("'65 Mustang", r"65"), ("Ford Mustang", r"mustang"),
    ("custom Raptor", r"custom (ford )?raptor"), ("Ford Raptor", r"raptor"), ("Ford GT", r"ford gt"), ("Honda Civic Type R", r"civic type"), ("Honda Civic", r"civic"), ("Honda S2000", r"s ?-?2000"),
    ("Infiniti Q60S", r"q ?-?60"), ("Jaguar F-Type R", r"jaguar"), ("Koenigsegg hypercar", r"k\w+ ?\w* hyper-? ?car|koenig"),
    ("Lamborghini Aventador", r"av[ea]nt?ador"), ("Lamborghini Countach", r"lamborghini [ck]\w+"), ("Lamborghini Diablo", r"diablo"), ("Lamborghini Huracan", r"h[ur]+[ar]*can|hurricane"),
    ("Lamborghini Murcielago", r"lamborghini m\w+|lago"), ("Range Rover", r"range rover"), ("Land Rover", r"land rover"), ("Lotus", r"lotus"),
    ("Mazda convertible", r"convertible"), ("Mazda Miata", r"miata|miato|mx-?5"), ("Mazda RX-7", r"rx ?-?7"), ("McLaren 570S", r"570"), ("McLaren F1", r"mclaren f-?1"), ("McLaren P1", r"p-?1"),
    ("McLaren race car", r"mclaren race"), ("McLaren", r"mclaren"), ("AMG GT", r"amg gt"), ("AMG Roadster", r"amg roa"), ("AMG Hatch", r"amg hatch|a45"),
    ("Mercedes AMG Coupe", r"amg coup"), ("custom Mercedes coupe", r"custom\w* \w+'?s? coup"), ("Mercedes G-Wagon", r"g-? ?wa|g63"), ("Mercury Cougar", r"cougar"),
    ("Mini Countryman", r"country ?man|kuntr\w+"), ("Mitsubishi Evo 10", r"evo ?-?(10|x\b)"), ("Mitsubishi Evo 9", r"evo ?-?(9|ix)"), ("custom Mitsubishi Evolution", r"evolution"),
    ("Nissan 180SX", r"180"), ("Nissan 350Z", r"350"), ("370Z Nismo", r"370"), ("Fairlady Z", r"fair ?-?lady"), ("Nissan GT-R Nismo", r"gt-?r nismo"), ("late model Nissan GT-R", r"gt-?r\b"),
    ("Nissan Silvia", r"s[iy]lvia"), ("classic Nissan Skyline", r"classic nissan"), ("Nissan Skyline", r"skyline"), ("Pagani hypercar", r"pagani|hyper-? ?car$"),
    ("Plymouth Barracuda", r"barracun?da"), ("Polestar 1", r"pole ?star"), ("Pontiac Firebird", r"firebird"), ("Porsche 918 hypercar", r"918"), ("Porsche 911", r"911"),
    ("Cayman GT4", r"cayman gt"), ("Porsche Cayman", r"cayman"), ("Porsche Panamera Turbo", r"panamera"), ("Subaru BRZ Premium", r"brz"), ("Subaru Impreza WRX", r"wrx"), ("Subaru Impreza", r"impreza|subaru prez"),
    ("Volkswagen Beetle", r"beetle"), ("classic Golf GTI", r"classic (vw |volkswagen )?golf"), ("late model Golf GTI", r"golf"), ("old Volvo 242", r"242"), ("classic Volvo", r"classic volvo"),
]
# By their neighbors, where the text is another car's, or two
SET = {
    "vPURSUIT_START_VL_VEHICLE_Track #772": "AMG Roadster", "vPURSUIT_START_VEHICLE_Track #340": "BMW X6", "vPURSUIT_START_VEHICLE_Track #420": "Porsche 911",
    "vPURSUIT_START_VEHICLE_Track #783": "classic Nissan Skyline", "vCONTROL_PURSUIT_START_VL_VEHICLE_Track #79": "AMG GT",
    "vREQUEST_SURRENDER_MAKE_Track #147": "Koenigsegg", "vREQUEST_SURRENDER_MAKE_Track #148": "Koenigsegg", "vREQUEST_SURRENDER_MAKE_Track #194": "Pagani", "vREQUEST_SURRENDER_MAKE_Track #231": "Pagani",
}
HEARD_MAKES = {"Infiniti": r"infinit[iy]", "Chevrolet": r"chevrolet|chevy", "Volkswagen": r"volkswagen|vw", "Mercedes": r"mercedes", "Polestar": r"pole ?star", "SRT": r"\bsrt\b"}


def heard(text, kind, makes):
    """Name of the car in the text; None for none, or for several makes."""
    text = text.lower()
    if kind == MAKES:
        found = [m for m in makes if re.search(HEARD_MAKES.get(m, r"\b" + m.lower() + r"\b"), text)]
        return found[0] if len(found) == 1 else None
    return next((name for name, pattern in HEARD if re.search(pattern, text)), None)


def between(names):
    """For each gap between two names, the names seen in it elsewhere, as often as they are."""
    seen = {}
    for size in (1, 2, 3):
        for i in range(len(names) - size - 1):
            part = names[i:i + size + 2]
            if None not in part:
                seen.setdefault((part[0], part[-1], size), Counter())[tuple(part[1:-1])] += 1
    return seen


def usual(seen, before, after, size):
    """The names in most gaps of a size between two names; None for none."""
    known = seen.get((before, after, size))
    if not known:
        return None
    part, times = known.most_common(1)[0]
    return part if times > known.total() * .6 else None


def filled(names):
    """Names with gaps of up to 3 filled, and the places filled."""
    seen, out, places = between(names), list(names), []
    i = 0
    while i < len(names):
        if names[i] is not None:
            i += 1
            continue
        end = i
        while end < len(names) and names[end] is None:
            end += 1
        known = usual(seen, names[i - 1], names[end], end - i) if 0 < i and end < len(names) else None
        if known:
            out[i:end] = known
            places += range(i, end)
        i = end
    return out, places


def odd(names):
    """Places with another name than the usual one between the same neighbors, and that name."""
    seen = between(names)
    known = ((i, usual(seen, names[i - 1], names[i + 1], 1)) for i in range(1, len(names) - 1) if names[i])
    return [(i, k[0]) for i, k in known if k and k[0] != names[i]]


def main():
    if len(sys.argv) != 4:
        sys.exit(__doc__)
    folder, names_file, out = map(Path, sys.argv[1:])
    with names_file.open(encoding="utf-8", newline="") as f:
        listed = list(csv.DictReader(f))
    makes = [r["name"] for r in listed if r["use"] == "make"]
    unknown = {name for name, _ in HEARD} ^ {r["name"] for r in listed if r["use"] != "make"}
    if unknown:
        sys.exit(f"names in only one of the script and {names_file.name}: {sorted(unknown)}")
    rows, unclear = [], []
    for kind in KINDS:
        lines = [line.split("\t") for line in (folder / f"{kind}.tsv").read_text(encoding="utf-8").splitlines()]
        lines.sort(key=lambda r: int(re.search(r"#(\d+)", r[0])[1]))
        names, places = filled([SET.get(r[0].removesuffix(".wav")) or heard(r[2], kind, makes) for r in lines])
        for i, ((file, _, text), name) in enumerate(zip(lines, names)):
            if name:
                rows.append((file.removesuffix(".wav"), name))
            if name is None or i in places:
                unclear.append(f"{file}: {name or 'no name'}{', from the order' if name else ''}: {text!r}")
        unclear += [f"{lines[i][0]}: {names[i]}, where {name} usually is: {lines[i][2]!r}" for i, name in odd(names)]
        print(f"{kind}: {sum(n is not None for n in names)} of {len(names)} files, {len(set(names) - {None})} names, {len(places)} from the order")
    out.write_text("file,name\n" + "".join(f"{f},{n}\n" for f, n in rows), encoding="utf-8", newline="\n")
    print(*unclear, sep="\n")


if __name__ == "__main__":
    main()
