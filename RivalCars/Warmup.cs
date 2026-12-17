using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using GTA.Math;

namespace RivalCars
{
    /// <summary>Compiles the mod's code in the background when scripts load; otherwise, the first rival stops the game for about 0.1 s. No game calls.</summary>
    static class Warmup
    {
        public static void Start()
        {
            new Thread(() =>
            {
                try
                {
                    Compile(typeof(Warmup).Assembly);
                    Drive();
                }
                catch (Exception)
                {
                    // On a thread of its own, an exception would end the game; without the warmup, the first rival is only slower.
                }
            })
            { IsBackground = true, Priority = ThreadPriority.BelowNormal }.Start();
        }

        /// <summary>Returns the number of methods compiled.</summary>
        public static int Compile(Assembly assembly)
        {
            const BindingFlags All = BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            int done = 0;
            foreach (Type type in assembly.GetTypes().Where(t => !t.ContainsGenericParameters))
            {
                foreach (MethodBase method in type.GetMethods(All).Cast<MethodBase>().Concat(type.GetConstructors(All & ~BindingFlags.Static)))
                {
                    if (!method.IsAbstract && !method.ContainsGenericParameters)
                    {
                        RuntimeHelpers.PrepareMethod(method.MethodHandle);
                        done++;
                    }
                }
            }
            return done;
        }

        /// <summary>Plans on made-up roads, for the library code used there.</summary>
        public static void Drive()
        {
            var way = new Vector3(0f, 1f, 0f);
            Vector3[] points = Enumerable.Range(0, 100).Select(i => way * (i * 30f)).ToArray();
            new RoutePlan(RoadMap.Of(new HumanRoads(), (points, new[] { 1, 0 }), (points, new[] { 0, 1 })), 1).Update(way * 90f, way);
            List<RoadNode> nodes = Enumerable.Range(0, 30).Select(i => new RoadNode(way * (i * 30f), way, RoadNode.HighwayFlag).With(Lanes.OneWay(2))).ToList();
            var driver = new RoadDriver(1f, 2.4f, new CarLimits(), new Style(), new HumanRoads(), 1);
            var traffic = new List<Obstacle> { new Obstacle(1, way * 180f, way * 20f, 1f, 2.4f, true) };
            for (int i = 0; i < 3; i++)
            {
                driver.Plan(i * 0.1, nodes, way * (90f + i * 6f), way * 60f, traffic, (p, d, l, s) => new Room(-6f, 6f));
                driver.Step(i * 0.1, 0.016f, way * (90f + i * 6f), way * 60f, way, false);
            }
        }
    }
}
