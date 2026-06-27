// =============================================================
//  Program.cs — CoolerDiagnostic
// =============================================================
using CoolerDiagnostic.Managers;
using CoolerDiagnostic.Models;
using System;
using System.Linq;
using System.Threading;

namespace CoolerDiagnostic
{
    class Program
    {
        static void Main(string[] args)
        {
            Console.Title = "CoolerDiagnostic";
            Console.OutputEncoding = System.Text.Encoding.UTF8;

            bool modoMonitor = args.Contains("--monitor");
            bool modoReport = args.Contains("--report");

            PrintHeader();

            using var sensors = new SensorManager();
            var analyzer = new ThermalAnalyzer();

            // ── Status dos providers
            Console.WriteLine("── Providers ────────────────────────────────────────");
            foreach (var (provider, available) in sensors.GetProviderStatus())
                Console.WriteLine($"  {provider,-15} {(available ? "✓ disponível" : "✗ indisponível")}");

            Console.WriteLine($"\n  Ativo: {sensors.ActiveProvider}\n");

            if (sensors.ActiveProvider == ProviderType.Unknown)
            {
                Console.WriteLine("[!] Nenhum provider disponível.");
                Console.WriteLine("    Verifique:");
                Console.WriteLine("    • HWiNFO64 rodando com Shared Memory habilitado");
                Console.WriteLine("    • Executando como Administrador");
                Console.ReadLine();
                return;
            }

            if (modoMonitor || modoReport)
                RunMonitor(sensors, analyzer, modoReport);
            else
                RunSingle(sensors);

            Console.WriteLine("\nPressione ENTER para finalizar.");
            Console.ReadLine();
        }

        static void RunSingle(SensorManager sensors)
        {
            var fans = sensors.GetFans().ToList();
            var temps = sensors.GetTemperatures().ToList();

            PrintSection("FANS (RPM)");
            if (!fans.Any())
                Console.WriteLine("  Nenhum sensor de fan disponível.");
            else
                foreach (var f in fans) PrintSensor(f);

            PrintSection("TEMPERATURAS");
            foreach (var t in temps.Take(12)) PrintSensor(t);

            Console.WriteLine($"\n  Fans: {fans.Count} | Temperaturas: {temps.Count}");
        }

        static void RunMonitor(SensorManager sensors, ThermalAnalyzer analyzer, bool printReport)
        {
            Console.Clear();
            Console.WriteLine("Monitoramento contínuo — pressione Q para encerrar\n");

            while (true)
            {
                if (Console.KeyAvailable && Console.ReadKey(true).Key == ConsoleKey.Q)
                    break;

                var cpuFan = sensors.GetFan(FanType.Cpu);
                var gpuFan = sensors.GetFan(FanType.Gpu);
                var cpuTemp = sensors.GetSensor("CPU Package") ??
                              sensors.GetSensor("CPU Core") ??
                              sensors.GetTemperatures().FirstOrDefault();

                var snapshot = analyzer.AddSample(cpuTemp, cpuFan);

                Console.SetCursorPosition(0, 2);
                Console.WriteLine($"  {DateTime.Now:HH:mm:ss}                              ");
                Console.WriteLine($"  CPU Fan  : {FormatReading(cpuFan),12}          ");
                Console.WriteLine($"  GPU Fan  : {FormatReading(gpuFan),12}          ");
                Console.WriteLine($"  CPU Temp : {(cpuTemp != null ? $"{cpuTemp.Value:F1} °C" : "N/A"),12}          ");
                Console.WriteLine($"  dT/dt    : {snapshot.DeltaTPerSecond:+0.000;-0.000} °C/s          ");
                Console.WriteLine($"  Tendência: {snapshot.TrendLabel,-35}");

                if (snapshot.FanResponseTime.HasValue)
                    Console.WriteLine($"  Fan resp.: {snapshot.FanResponseTime.Value.TotalMilliseconds:F0} ms   ");

                Thread.Sleep(1000);
            }

            if (printReport)
            {
                Console.WriteLine("\n── Relatório Térmico ────────────────────────────────");
                Console.WriteLine(analyzer.GenerateReport().ToString());
            }
        }

        static string FormatReading(SensorReading r)
        {
            if (r == null || r.Quality == SensorQuality.Unavailable) return "N/A";
            if (r.Quality == SensorQuality.Invalid) return $"{r.Value:F0} [INVÁLIDO]";
            return $"{r.Value:F0} {r.Unit}";
        }

        static void PrintSensor(SensorReading r)
        {
            string q = r.Quality switch
            {
                SensorQuality.Good => "✓",
                SensorQuality.Invalid => "✗",
                SensorQuality.Estimated => "~",
                SensorQuality.Unavailable => "-",
                _ => "?"
            };
            Console.WriteLine($"  {q} [{r.Provider,-13}] {r.Name,-32} = {r.Value,8:F1} {r.Unit}");
        }

        static void PrintSection(string title) =>
            Console.WriteLine($"\n── {title} ────────────────────────────────────────");

        static void PrintHeader()
        {
            Console.WriteLine("╔══════════════════════════════════════════════════╗");
            Console.WriteLine("║  CoolerDiagnostic  —  Fan RPM & Thermal Monitor  ║");
            Console.WriteLine("╚══════════════════════════════════════════════════╝\n");
        }
    }
}