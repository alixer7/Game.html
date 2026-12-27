using System;
using System.Globalization;

namespace Overcrest.Lab
{
    public static class Program
    {
        public static int Main(string[] args)
        {
            CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            string cmd = args.Length > 0 ? args[0] : "help";
            var rest = new string[Math.Max(0, args.Length - 1)];
            Array.Copy(args, 1, rest, 0, rest.Length);
            switch (cmd)
            {
                case "bench": return Bench.Run(rest);
                case "proving": return Proving.Run(rest);
                case "crash": return Crash.Run(rest);
                case "check": return Checks.Run(rest);
                case "bumps": return Bumps.Run(rest);
                case "shot": return Shots.Run(rest);
                case "car": return CarShots.Run(rest);
                case "game": return Player.Run(rest);
                case "stage": return StageRun.Run(rest);
                case "audio": return Audio.SoundFiles.Run(rest);
                case "unity": return UnityProject.UnityFiles.Run(rest);
                case "phonepack": return PhonePack.Run(rest);
                case "phone": return PhoneRun.Run(rest);
                case "shaders": return ShaderCheck.Run(rest);
                case "load": return Load.Run(rest);
                case "layout": return LayoutReport.Run(rest);
                case "best": return Best.Run(rest);
                case "grade": return Grade.Run(rest);
                case "measure": return Measure.Run(rest);
                case "ride": return Ride.Run(rest);
                case "medals": return Best.Medals(rest);
                case "ghosts": return Best.Ghosts(rest);
                case "pace": return Best.PaceReport(rest);
                case "touch": return Best.Touch(rest);
                case "monkey": return Monkey.Run(rest);
                case "crowd": return Crowd.Run(rest);
                case "carfile": return CarShots.Export(rest);
                case "report": return Report.Run(rest);
                case "impostor": return Impostor.Run(rest);
                case "trace": return Report.Trace(rest);
                case "nodes": return Report.Nodes(rest);
                case "near": return Report.Near(rest);
                case "land": return Report.Land(rest);
                case "map": return MapPlan.Run(rest);
                case "landcheck": return LandCheck.Run(rest);
                case "plan": return Report.Plan(rest);
                case "line": return Report.LineDump(rest);
                default:
                    Console.WriteLine("commands: bench, check, proving [every]");
                    return 0;
            }
        }
    }
}
