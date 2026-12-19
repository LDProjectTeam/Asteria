using System.Windows.Forms;

namespace Asteria.Migrator;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        var options = MigrationOptions.Parse(args);

        if (options.ShowHelp)
        {
            ShowHelp();
            return 0;
        }

        if (options.Silent)
        {
            var service = new MigrationService(options);
            var result = service.Run(Console.WriteLine);
            return result.Success ? 0 : 1;
        }

        Application.SetHighDpiMode(HighDpiMode.SystemAware);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new MigrationForm(options));
        return 0;
    }

    private static void ShowHelp()
    {
        const string help = """
            Asteria Migrator - переход с Vellum или Nexora на Asteria.

            Использование:
              Asteria-Migrator.exe                 обычный запуск с окном
              Asteria-Migrator.exe --silent        без окна, результат в лог
              Asteria-Migrator.exe --dry-run       показать план и ничего не менять

            Параметры:
              --no-profile        не переносить профиль (%APPDATA%\Vellum -> %APPDATA%\Asteria)
              --no-data           не переносить Library, data и tools из старой папки
              --no-library        не переносить папку Library
              --copy-library      скопировать Library вместо перемещения
              --no-download       не скачивать установщик автоматически
              --uninstall-old     удалить старую версию лаунчера
              --no-launch         не запускать Asteria после переноса
              --installer <path>  явно указать Asteria-Setup-*.exe
              --install-dir <path>  куда установить Asteria (передаётся setup)
              --roaming <path>    другой каталог профилей (для проверки)
              --install-root <path>  другой каталог установки (для проверки)
              --log <path>        файл журнала
              --help              эта справка

            Журнал по умолчанию: %TEMP%\Asteria-Migrator.log
            """;

        var log = Path.Combine(Path.GetTempPath(), "Asteria-Migrator.log");
        try
        {
            File.WriteAllText(log, help);
        }
        catch
        {
            // A read-only temp directory must not break the help output.
        }

        MessageBox.Show(help, "Asteria Migrator", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }
}
