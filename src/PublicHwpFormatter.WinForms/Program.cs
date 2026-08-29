namespace PublicHwpFormatter.WinForms;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        if (args.Length == 1 && string.Equals(args[0], "--inspect-selection", StringComparison.Ordinal))
        {
            try
            {
                var session = Hwp.HwpRunningObjectFactory.Attach();
                session.EnsureOpenDocument();
                Console.WriteLine(session.DescribeSelectedParagraphs());
            }
            catch (Exception exception)
            {
                Console.Error.WriteLine("inspection_failed=" + exception.GetType().Name + ";message=" + exception.Message);
            }

            return;
        }

        if (args.Length is 1 or 2 && string.Equals(args[0], "--smoke-test-hwp", StringComparison.Ordinal))
        {
            string report;
            try
            {
                report = Hwp.HwpSmokeTest.Run();
            }
            catch (Exception exception)
            {
                report = "smoke_test_failed=" + exception.GetType().Name + ";message=" + exception.Message;
                Environment.ExitCode = 1;
            }

            if (args.Length == 2)
            {
                File.WriteAllText(args[1], report, new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            }
            else
            {
                Console.WriteLine(report);
            }

            return;
        }

        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
    }
}
