using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using RivalCars.Heat;
using Xunit;

namespace RivalCars.Tests
{
    public class VoiceCarTests
    {
        static readonly KeyValuePair<string, string>[] NoEntries = Array.Empty<KeyValuePair<string, string>>();
        static readonly VoiceCars Cars = new VoiceCars(Lines("car_names.csv"), Lines("car_lines.csv"));

        static string[] Lines(string name) => File.ReadAllLines(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, name));

        static KeyValuePair<string, string>[] Shipped => RunSettings.Lines(File.ReadAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "HeatRun.ini")))
            .Where(l => l.Section == "VoiceCars").Select(l => new KeyValuePair<string, string>(l.Name, l.Value)).ToArray();

        static VoiceCar Find(string display, string full, string make, params KeyValuePair<string, string>[] entries) =>
            Cars.Find(new CarNames { Display = display, Full = full, Make = make }, entries, out _);

        /// <summary>Names from the files of add-on cars. A make with no text is its label.</summary>
        [Theory]
        [InlineData("918", "918 Spyder 2015", "Porsche", "Porsche 918 hypercar", "Porsche")]
        [InlineData("f4090", "F40 '90", "Ferrari", "Ferrari F40", "Ferrari")]
        [InlineData("FD", "Mazda RX-7(FD3S)", "Honda", "Mazda RX-7", "Mazda")]
        [InlineData("FC3S", "", "MAZDA", "Mazda RX-7", "Mazda")]
        [InlineData("nsx", "Honda NSX-R (NA1) '1992", "Honda", "'90s Honda NSX", "Honda")]
        [InlineData("r32", "Nissan Skyline GT-R(BNR32)", "Nissan", "Nissan Skyline", "Nissan")]
        [InlineData("skyline", "Skyline GT-R (BNR34)", "Nissan", "Nissan Skyline", "Nissan")]
        [InlineData("r35", "Nissan GT-R(R35)", "nissan", "late model Nissan GT-R", "Nissan")]
        [InlineData("Diablo SV", "", "Lamborghini", "Lamborghini Diablo", "Lamborghini")]
        [InlineData("E63AMG", "E63 AMG", "Mercedes Benz", null, "Mercedes")]
        [InlineData("ff50", "", "FERRARI", null, "Ferrari")]
        [InlineData("FXX", "FXX 2005", "Ferrari", null, "Ferrari")]
        [InlineData("por959", "959 '87", "Porsche", null, "Porsche")]
        [InlineData("xj220", "", "JAGUAR", null, "Jaguar")]
        [InlineData("nisgtir", "Nissan Sunny GTI-R '91", "Nissan", null, "Nissan")]
        [InlineData("nissunny", "Nissan Sunny '91", "Nissan", null, "Nissan")]
        [InlineData("er34", "", "D1", "Nissan Skyline", "Nissan")]
        [InlineData("GTR96", "GTR96", "McLaren", "McLaren F1", "McLaren")]
        public void FindsAddOnCars(string display, string full, string make, string model, string found)
        {
            VoiceCar car = Find(display, full, make, Shipped);
            Assert.Equal((model, found), (car.Model, car.Make));
        }

        [Theory]
        [InlineData("a80", "", "D1")]
        [InlineData("mr2sw20", "MR-2 GT (SW-20)", "Toyota")]
        // Cars of the game.
        [InlineData("COMET2", "Comet", "Pfister")]
        [InlineData("ELEGY", "Elegy RH8", "Annis")]
        public void OthersHaveNoLines(string display, string full, string make) => Assert.Null(Find(display, full, make, Shipped));

        [Theory]
        [InlineData("Ford Mustang GT '15", "Ford Mustang")]
        [InlineData("Honda Civic Type-R", "Honda Civic Type R")]
        [InlineData("Mercedes-AMG GT", "AMG GT")]
        [InlineData("Lotus Exige", "Lotus Exige S")]
        [InlineData("Lotus Elise", "Lotus")]
        [InlineData("Pagani Huayra", "Pagani Huayra")]
        [InlineData("Pagani Zonda", "Pagani hypercar")]
        [InlineData("2017 Ferrari FXX-K", "Ferrari FXX K Evo")]
        [InlineData("Ferrari FXX", null)]
        [InlineData("Range Rover Sport SVR", "Range Rover Sport")]
        [InlineData("Range Rover Evoque", "Range Rover")]
        [InlineData("Mercedes-Benz C63 AMG Coupe", "Mercedes C63 AMG")]
        [InlineData("Alfa Romeo 4C", null)]
        [InlineData("Dodge Charger", null)]
        public void TheMostExactNameCounts(string full, string model) => Assert.Equal(model, Find("car", full, "").Model);

        [Fact]
        public void EntriesCountFirst()
        {
            KeyValuePair<string, string>[] By(string name) => new[] { new KeyValuePair<string, string>("fd", name) };
            VoiceCar Fd(string name) => Find("FD", "Mazda RX-7(FD3S)", "Honda", By(name));
            Assert.Equal("classic Nissan Skyline", Fd("Classic Nissan Skyline").Model);
            Assert.Equal((null, "Ferrari"), (Fd("ferrari").Model, Fd("ferrari").Make));
            Assert.Null(Fd("none"));
            // One that police don't use is told, and the car's names count.
            VoiceCar car = Cars.Find(new CarNames { Display = "FD", Full = "Mazda RX-7", Make = "" }, By("Toyota Supra"), out string problem);
            Assert.Equal(("Mazda RX-7", "no police lines for Toyota Supra"), (car.Model, problem));
        }

        [Fact]
        public void EveryShippedEntryIsAName()
        {
            Assert.NotEmpty(Shipped);
            Assert.All(Shipped, e => Assert.Contains(e.Value, Cars.Names));
        }

        static string[] Files(string kind, int count) => Enumerable.Range(1, count).Select(i => kind + "_Track #" + i).ToArray();

        static readonly string[] Generic = CopVoices.Kinds.SelectMany(k => Files(k, 9)).ToArray();

        static Dictionary<string, List<string>> CarFiles(VoiceCar car) =>
            CarVoices.Files(Cars, car, Lines("car_lines.csv").Skip(1).Select(l => l.Split(',')[0]).Concat(Files("bCONTROL_VEHICLE_REQUEST", 3)).Concat(Files("bCONTROL_PURSUIT_START_VL_UNIT", 4)));

        /// <summary>What's said for count events, each with its answers.</summary>
        static List<List<string>> Say(VoiceCar car, CopLine line, int count, string share = "100", bool inCar = true)
        {
            HeatConfig config = HeatSettings.From("[Voices]\nCarChase = " + share + "\nCarChaseAgain = " + share + "\nCarOrders = " + share + "\n");
            var voices = new CopVoices(Generic, new Random(3), null, CarFiles(car));
            var said = new List<List<string>>();
            for (int i = 1; i <= count; i++)
            {
                int now = i * 100000;
                voices.Want(now, line);
                var one = new List<string>();
                for (string file = voices.Next(now, false, config, inCar); file != null; file = voices.Next(now += 1000, false, config, inCar))
                {
                    one.Add(file);
                    voices.Next(now += 1000, true, config, inCar);
                    voices.Next(now += 1000, false, config, inCar);
                }
                said.Add(one);
            }
            return said;
        }

        static bool Names(string file) => file.IndexOf("VEHICLE_Track", StringComparison.Ordinal) >= 0 && !file.StartsWith("b", StringComparison.Ordinal) || file.Contains("VEHICLE_NIGHT") || file.Contains("_MAKE") || file.IndexOf(CarVoices.Joint) >= 0;

        [Fact]
        public void AChaseStartsWithTheCarsModel()
        {
            foreach (CopLine line in new[] { CopLine.Chase, CopLine.ChaseAgain })
            {
                StartsWithTheModel(line);
            }
        }

        static void StartsWithTheModel(CopLine line)
        {
            VoiceCar car = Find("FD", "Mazda RX-7(FD3S)", "Honda");
            var own = new HashSet<string>(Lines("car_lines.csv").Where(l => l.EndsWith(",Mazda RX-7", StringComparison.Ordinal)).Select(l => l.Split(',')[0]));
            List<List<string>> said = Say(car, line, 60);
            Assert.All(said, s => Assert.True(s.Count == 2 || s.Count == 3));
            Assert.All(said, s => Assert.Contains(s, Names));
            Assert.All(said.SelectMany(s => s).Where(Names), f => Assert.Contains(f.Split(CarVoices.Joint).Last(), own));
            // A question for the car is answered with it.
            Assert.All(said.Where(s => s.Count == 3), s => Assert.StartsWith("vPURSUIT_START_VEHICLE", s[2], StringComparison.Ordinal));
            Assert.Contains(said, s => s.Count == 3);
            Assert.Contains(said.SelectMany(s => s), f => f.StartsWith("bCONTROL_PURSUIT_START_VL_UNIT", StringComparison.Ordinal) && f.Contains("|vCONTROL_PURSUIT_START_VL_VEHICLE_Track"));
        }

        /// <summary>However many first halves of a sentence there are.</summary>
        [Fact]
        public void TheDispatcherSaysWholeSentencesAsOftenAsJoinedOnes()
        {
            List<List<string>> said = Say(Find("FD", "Mazda RX-7(FD3S)", "Honda"), CopLine.Chase, 600);
            Assert.InRange(said.Count(s => s[1].Contains("VEHICLE_NIGHT")), 150, 250);
            Assert.InRange(said.Count(s => s[1].IndexOf(CarVoices.Joint) >= 0), 150, 250);
            Assert.InRange(said.Count(s => s.Count == 3), 150, 250);
        }

        /// <summary>voices_heard.txt keeps them from one run to the next.</summary>
        [Fact]
        public void CarLinesHeardInARunWaitInTheNext()
        {
            HeatConfig config = HeatSettings.From("[Voices]\nCarOrders = 100\n");
            Dictionary<string, List<string>> files = CarFiles(Find("xj220", "", "JAGUAR"));
            int count = files["vREQUEST_SURRENDER_MAKE"].Count;
            var heard = new HashSet<string>();
            var said = new List<string>();
            for (int run = 0; run < count; run++)
            {
                var voices = new CopVoices(Generic, new Random(run), heard, files);
                voices.Want(1000, CopLine.Order);
                said.Add(voices.Next(1000, false, config, true));
            }
            Assert.Equal(files["vREQUEST_SURRENDER_MAKE"].OrderBy(f => f), said.OrderBy(f => f));
        }

        /// <summary>The line for the exact car, and those of the more general name.</summary>
        [Fact]
        public void AnExactCarSharesLines()
        {
            string[] Lines(string full) => Say(Find("car", full, ""), CopLine.Chase, 80).SelectMany(s => s).Where(f => f.StartsWith("vPURSUIT_START_VL_VEHICLE", StringComparison.Ordinal)).Distinct().ToArray();
            const string Huayra = "vPURSUIT_START_VL_VEHICLE_Track #422";
            Assert.Contains(Huayra, Lines("Pagani Huayra"));
            Assert.InRange(Lines("Pagani Huayra").Length, 6, 20);
            Assert.DoesNotContain(Huayra, Lines("Pagani Zonda"));
        }

        /// <summary>The dispatcher has no line for it.</summary>
        [Fact]
        public void ACarOnlyOfficersNameGetsAGenericAnswer()
        {
            Assert.All(Say(Find("car", "Mercedes C63 AMG", ""), CopLine.Chase, 10), s =>
            {
                Assert.Equal(2, s.Count);
                Assert.Equal("vPURSUIT_START_VL_VEHICLE_Track #414", s[0]);
                Assert.StartsWith("bCONTROL_PURSUIT_START_GENERIC", s[1], StringComparison.Ordinal);
            });
        }

        [Fact]
        public void WithOnlyTheMakeOrdersNameIt()
        {
            VoiceCar car = Find("xj220", "", "JAGUAR");
            Assert.DoesNotContain(Say(car, CopLine.Chase, 40).SelectMany(s => s), Names);
            Assert.All(Say(car, CopLine.Order, 20), s => Assert.StartsWith("vREQUEST_SURRENDER_MAKE", Assert.Single(s), StringComparison.Ordinal));
        }

        [Fact]
        public void TheRestIsGeneric()
        {
            VoiceCar car = Find("FD", "Mazda RX-7(FD3S)", "Honda");
            Assert.InRange(Say(car, CopLine.Order, 400, "30").Count(s => s.Any(Names)), 90, 150);
            Assert.DoesNotContain(Say(car, CopLine.Order, 40, "0").SelectMany(s => s), Names);
            Assert.DoesNotContain(Say(car, CopLine.Order, 40, inCar: false).SelectMany(s => s), Names);
            Assert.DoesNotContain(Say(null, CopLine.Chase, 40).SelectMany(s => s), Names);
            Assert.DoesNotContain(Say(car, CopLine.Found, 40).SelectMany(s => s), Names);
        }

        [Fact]
        public void ChasesAndOrdersHaveTheirOwnShares()
        {
            VoiceCar car = Find("FD", "Mazda RX-7(FD3S)", "Honda");
            int Named(CopLine line, string own)
            {
                HeatConfig config = HeatSettings.From("[Voices]\nCarChase = 0\nCarChaseAgain = 0\nCarOrders = 0\n".Replace(own + " = 0", own + " = 100"));
                var voices = new CopVoices(Generic, new Random(3), null, CarFiles(car));
                return Enumerable.Range(1, 50).Count(i =>
                {
                    voices.Clear();
                    voices.Want(i * 100000, line);
                    string first = voices.Next(i * 100000, false, config, true);
                    return first.StartsWith("v", StringComparison.Ordinal) || first.StartsWith("bPURSUIT_START_GENERIC", StringComparison.Ordinal) && line == CopLine.ChaseAgain;
                });
            }
            foreach ((CopLine line, string own) in new[] { (CopLine.ChaseAgain, "CarChaseAgain"), (CopLine.Order, "CarOrders") })
            {
                Assert.Equal(50, Named(line, own));
                Assert.All(new[] { "CarChase", "CarChaseAgain", "CarOrders" }.Where(k => k != own), k => Assert.Equal(0, Named(line, k)));
            }
            Assert.InRange(Named(CopLine.Chase, "CarChase"), 20, 50);
            Assert.Equal(0, Named(CopLine.Chase, "CarChaseAgain"));
        }

        /// <summary>Every model has lines for a chase's start, and every make for orders.</summary>
        [Fact]
        public void EveryNameHasFiles()
        {
            foreach (string name in Cars.Names)
            {
                VoiceCar car = Cars.Find(new CarNames { Display = "x" }, new[] { new KeyValuePair<string, string>("x", name) }, out _);
                Dictionary<string, List<string>> files = CarFiles(car);
                Assert.True(files.ContainsKey("vREQUEST_SURRENDER_MAKE"), name);
                Assert.True(car.Model == null || files.ContainsKey("vPURSUIT_START_VL_VEHICLE"), name);
            }
        }
    }
}
