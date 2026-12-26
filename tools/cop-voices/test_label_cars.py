"""Checks label_cars.py on made-up text, and car_lines.csv against car_names.csv."""
import csv
import unittest
from collections import Counter
from pathlib import Path

import label_cars as c
import pack_voices

HERE = Path(__file__).resolve().parent


def rows(name):
    with (HERE / name).open(encoding="utf-8", newline="") as f:
        return list(csv.DictReader(f))


class Label(unittest.TestCase):
    def test_hears_the_more_exact_name(self):
        for text, name in (("Suit of a classic Nissan Skyline.", "classic Nissan Skyline"), ("Suspect is in a Nissan Skyline.", "Nissan Skyline"), ("Vehicle is a Ferrari 458 Spyder.", "Ferrari 458 Spider"),
                           ("It's a LaFerrari.", "LaFerrari"), ("In an accurate NSX", "Acura NSX"), ("In a '90s Honda NSX", "'90s Honda NSX"), ("Starting pursuit of a Pagani Huayra.", "Pagani Huayra"), ("In a Pagani hypercar.", "Pagani hypercar"), ("Pull over.", None)):
            self.assertEqual(c.heard(text, c.KINDS[0], []), name, text)

    def test_hears_makes_one_at_a_time(self):
        makes = ["Ferrari", "Mini", "Infiniti"]
        self.assertEqual(c.heard("Driver of the infinity, pull over.", c.MAKES, makes), "Infiniti")
        self.assertIsNone(c.heard("You and the Ferrari stop now. You in the Mini", c.MAKES, makes))

    def test_fills_gaps_by_the_order(self):
        self.assertEqual(c.filled(list("abcd") + ["a", None, "c", "d"] + list("abcd")), (list("abcd") * 3, [5]))
        self.assertEqual(c.filled(["a", None, "z"]), (["a", None, "z"], []))

    def test_finds_names_that_dont_fit(self):
        self.assertEqual(c.odd(list("abcdabcdaxcd")), [(9, "b")])


class Lines(unittest.TestCase):
    def test_every_car_has_its_lines(self):
        names = rows("car_names.csv")
        use = {r["name"]: r["use"] for r in names}
        # Exact cars, in one file each; they share the lines of another name, where there is one.
        exact = {r["name"] for r in names if r["like"]} | {"Mercedes C63 AMG"}
        self.assertLessEqual({r["like"] for r in names} - {""}, set(use) - exact)
        found = Counter((r["name"], r["file"].split("_Track")[0]) for r in rows("car_lines.csv"))
        self.assertEqual({name for name, _ in found}, set(use))
        for name, kind in use.items():
            for lines in c.KINDS[-1:] if kind == "make" and name not in ("Lotus", "McLaren", "Land Rover") else c.KINDS[:2] if kind != "make" else []:
                self.assertGreaterEqual(found[name, lines], 6 if name not in exact else lines == c.KINDS[0], (name, lines))

    def test_packs_have_no_kind_in_common(self):
        self.assertFalse(set(pack_voices.kinds()) & set(pack_voices.kinds(True)))
        self.assertLessEqual(set(c.KINDS), set(pack_voices.kinds(True)))


if __name__ == "__main__":
    unittest.main()
