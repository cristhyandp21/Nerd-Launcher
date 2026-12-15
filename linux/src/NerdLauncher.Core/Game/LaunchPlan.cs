using System.Diagnostics;

namespace NerdLauncher.Core.Game;

/// <summary>Resultado da preparação: tudo o que é preciso para iniciar o processo Java.</summary>
public sealed class LaunchPlan
{
    public required string Java { get; init; }
    public required IReadOnlyList<string> Arguments { get; init; }
    public required string GameDirectory { get; init; }
    public required string Classpath { get; init; }
    public required string MainClass { get; init; }
    public required int JavaMajor { get; init; }

    public ProcessStartInfo ToStartInfo()
    {
        // ArgumentList passa cada argumento separado para execve: não há regras de aspas do Windows no Linux.
        var start = new ProcessStartInfo(Java)
        {
            WorkingDirectory = GameDirectory, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardError = true, RedirectStandardOutput = true
        };
        foreach (var a in Arguments) start.ArgumentList.Add(a);
        foreach (var variable in new[] { "_JAVA_OPTIONS", "JAVA_TOOL_OPTIONS", "JDK_JAVA_OPTIONS" })
            start.Environment.Remove(variable);
        return start;
    }

    /// <summary>Linha de comando para exibir/logar, com o token de acesso mascarado.</summary>
    public string Display()
    {
        var shown = new List<string>();
        for (int i = 0; i < Arguments.Count; i++)
        {
            var a = Arguments[i];
            if (i > 0 && Arguments[i - 1] == "--accessToken" && a != "0") a = "***";
            shown.Add(a.Any(char.IsWhiteSpace) || a.Contains('\'') ? "'" + a.Replace("'", "'\\''") + "'" : a);
        }
        return Java + " " + string.Join(' ', shown);
    }
}
