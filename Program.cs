namespace SilkroadNavMeshStudio;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        if (args.Any(arg => string.Equals(arg, "--self-test", StringComparison.OrdinalIgnoreCase)))
        {
            var results = SelfTestRunner.RunAsync().GetAwaiter().GetResult();
            string reportPath = Path.Combine(Path.GetTempPath(), "SilkroadNavMeshStudio-self-test.log");
            File.WriteAllLines(reportPath, results);
            Environment.ExitCode = results.Any(line => line.StartsWith("[FAIL]", StringComparison.Ordinal)) ? 1 : 0;
            return;
        }

        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
    }
}
