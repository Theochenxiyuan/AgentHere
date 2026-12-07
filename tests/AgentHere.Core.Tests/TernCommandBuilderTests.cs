using System.Diagnostics;
using System.Text;
using AgentHere.Core.Config;
using AgentHere.Core.Execution;
using Xunit;

namespace AgentHere.Core.Tests;

public sealed class TernCommandBuilderTests
{
    [Fact]
    public void BuildNewTabArguments_WrapsCommandAfterSeparator()
    {
        var command = TernCommandBuilder.BuildShellSafeCommand("& 'omp.exe'");

        var args = TernCommandBuilder.BuildNewTabArguments(@"D:\Work\a b", command);

        Assert.Equal(["new", "tab", "--cwd", @"D:\Work\a b", "--json", "--"], args.Take(6));
        Assert.Equal(command, args.Skip(6));
        Assert.Equal(
            ["powershell.exe", "-NoLogo", "-NoProfile", "-NonInteractive", "-EncodedCommand"],
            command.Take(5));
        Assert.Equal("& 'omp.exe'", Encoding.Unicode.GetString(Convert.FromBase64String(command[5])));
        Assert.Matches("^[A-Za-z0-9+/=]+$", command[5]);
    }

    [Fact]
    public void BuildNewTabArguments_OmitsBlankCwd()
    {
        var args = TernCommandBuilder.BuildNewTabArguments("  ", ["powershell.exe"]);

        Assert.Equal(["new", "tab", "--json", "--", "powershell.exe"], args);
    }

    [Fact]
    public void BuildWindowAndFocusArguments()
    {
        Assert.Equal(["-e", "powershell.exe", "-NoLogo"], TernCommandBuilder.BuildWindowLaunchArguments(["powershell.exe", "-NoLogo"]));
        Assert.Equal(["focus", "64424509442"], TernCommandBuilder.BuildFocusArguments(" 64424509442 "));
        Assert.Equal(["ls", "--json"], TernCommandBuilder.BuildListArguments());
    }

    [Theory]
    [InlineData("plain", "plain")]
    [InlineData("", "\"\"")]
    [InlineData("--%", "\"--%\"")]
    [InlineData("--%x", "--%x")]
    [InlineData("a\"b", "a\\\"b")]
    [InlineData("say \"hi\"", "say \\\"hi\\\"")]
    [InlineData("x\\\"y", "x\\\\\\\"y")]
    [InlineData("tail\\", "tail\\")]
    [InlineData("a b\\", "a b\\\\")]
    [InlineData("x\n\\", "x\n\\\\")]
    [InlineData("C:\\path\\file", "C:\\path\\file")]
    public void EscapeForLegacyNativeArgument_FollowsWindowsPowerShellQuoting(string value, string expected)
    {
        Assert.Equal(expected, TernCommandBuilder.EscapeForLegacyNativeArgument(value));
    }

    [Fact]
    public void QuotePowerShellLiteral_DoublesEverySingleQuoteCharacter()
    {
        Assert.Equal("'it''s ‘‘x’’ ‚‚y‛‛ $env:A `n'", TernCommandBuilder.QuotePowerShellLiteral("it's ‘x’ ‚y‛ $env:A `n"));
    }

    [Fact]
    public void BuildLaunchScript_QuotesExecutableAndEscapesArguments()
    {
        var payload = new ExecutionPayload(
            Cwd: @"D:\Work",
            FileName: @"C:\Users\O'Neil\omp.exe",
            Arguments: ["--", "say \"hi\" it's"],
            TargetDisplayName: "OMP");

        Assert.Equal(
            "& 'C:\\Users\\O''Neil\\omp.exe' '--' 'say \\\"hi\\\" it''s'; exit $LASTEXITCODE",
            TernCommandBuilder.BuildLaunchScript(payload));
    }

    [Fact]
    public void BuildFileBootstrapScript_ReadsDeletesAndRunsScript()
    {
        var script = TernCommandBuilder.BuildFileBootstrapScript(@"C:\Users\O'Neil\AppData\Local\Temp\AgentHere\payloads\tern-1.ps1");

        Assert.Contains("$p = 'C:\\Users\\O''Neil\\AppData\\Local\\Temp\\AgentHere\\payloads\\tern-1.ps1'", script);
        Assert.Contains("Remove-Item -LiteralPath $p", script);
        Assert.EndsWith("& ([ScriptBlock]::Create($s)); exit $LASTEXITCODE", script);
    }

    [Fact]
    public void FitsInline_ChecksEncodedPayloadLength()
    {
        Assert.True(TernCommandBuilder.FitsInline(TernCommandBuilder.BuildShellSafeCommand(new string('a', 1000))));
        Assert.False(TernCommandBuilder.FitsInline(TernCommandBuilder.BuildShellSafeCommand(new string('a', 5000))));
    }

    [Fact]
    public void TryParseCreatedBlockId_ReadsJsonBlock()
    {
        Assert.Equal("64424509442", TernCommandBuilder.TryParseCreatedBlockId("{\n  \"session\": 4,\n  \"tab\": 64424509441,\n  \"block\": 64424509442\n}\n"));
        Assert.Equal("7", TernCommandBuilder.TryParseCreatedBlockId("{\"block\":\" 7 \"}"));
        Assert.Null(TernCommandBuilder.TryParseCreatedBlockId("not json"));
        Assert.Null(TernCommandBuilder.TryParseCreatedBlockId("{\"tab\":1}"));
        Assert.Null(TernCommandBuilder.TryParseCreatedBlockId("  "));
    }

    [Fact]
    public void TryExtractErrorMessage_StripsCommandPrefix()
    {
        Assert.Equal(
            "no Tern is running (no session daemon on \\\\.\\pipe\\x)",
            TernCommandBuilder.TryExtractErrorMessage("tern ls: no Tern is running (no session daemon on \\\\.\\pipe\\x)\n"));
        Assert.Equal("bad block", TernCommandBuilder.TryExtractErrorMessage("tern new tab: bad block"));
        Assert.Equal("plain failure", TernCommandBuilder.TryExtractErrorMessage("  plain failure "));
        Assert.Null(TernCommandBuilder.TryExtractErrorMessage(" \r\n"));
    }

    [Fact]
    public void AgentTerminalEnvironments_NormalizesTern()
    {
        Assert.Equal(AgentTerminalEnvironments.Tern, AgentTerminalEnvironments.Normalize("tern"));
        Assert.Equal(AgentTerminalEnvironments.Tern, AgentTerminalEnvironments.Normalize("TERN"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EncodedLaunch_PreservesArgumentsThroughWindowsPowerShell(bool viaScriptFile)
    {
        var powershell = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
        if (!OperatingSystem.IsWindows() || !File.Exists(powershell))
        {
            return;
        }

        var expected = new[]
        {
            "say \"hi\" and 'single'",
            "a\"b",
            "\"whole\"",
            "x\\\"y",
            "a b\\",
            "C:\\path with space\\",
            "tail\\",
            string.Empty,
            "中文 \"引号\" ‘弯引号’ “双弯”",
            "line1\nline \"2\"\n",
            "x\n\\",
            "tab\t\"x\"",
            "--model",
            "a & b | c > d % e ^ f !x! $env:PATH `n $(whoami) @(1)",
            "\\\"",
            "   ",
            "--%",
        };

        var outputFile = Path.Combine(Path.GetTempPath(), $"agenthere-tern-argv-{Guid.NewGuid():N}.txt");
        try
        {
            // The echo reads the process argv as the CRT splits it, which is what a native target such as omp sees.
            var echo = Path.Combine(Path.GetTempPath(), $"agenthere-tern-echo-{Guid.NewGuid():N}.ps1");
            File.WriteAllText(
                echo,
                "$all = [Environment]::GetCommandLineArgs(); $i = [Array]::IndexOf($all, $env:AGENTHERE_ECHO_SCRIPT); " +
                "[IO.File]::WriteAllText($env:AGENTHERE_ECHO_OUT, (($all[($i + 1)..($all.Length - 1)] | ForEach-Object { [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($_)) }) -join ','))",
                new UTF8Encoding(true));
            try
            {
                var payload = new ExecutionPayload(
                    Cwd: Path.GetTempPath(),
                    FileName: powershell,
                    Arguments: ["-NoProfile", "-ExecutionPolicy", "Bypass", "-File", echo, .. expected],
                    TargetDisplayName: "echo");
                var scriptFile = Path.Combine(Path.GetTempPath(), $"agenthere-tern-launch-{Guid.NewGuid():N}.ps1");
                if (viaScriptFile)
                {
                    File.WriteAllText(scriptFile, TernCommandBuilder.BuildInvocation(payload.FileName, payload.Arguments), new UTF8Encoding(false));
                }

                var command = TernCommandBuilder.BuildShellSafeCommand(viaScriptFile
                    ? TernCommandBuilder.BuildFileBootstrapScript(scriptFile)
                    : TernCommandBuilder.BuildLaunchScript(payload));

                var startInfo = new ProcessStartInfo(command[0]) { UseShellExecute = false, CreateNoWindow = true };
                foreach (var arg in command.Skip(1))
                {
                    startInfo.ArgumentList.Add(arg);
                }

                startInfo.Environment["AGENTHERE_ECHO_OUT"] = outputFile;
                startInfo.Environment["AGENTHERE_ECHO_SCRIPT"] = echo;
                using var process = Process.Start(startInfo)!;
                Assert.True(process.WaitForExit(30_000));
                Assert.Equal(0, process.ExitCode);
                Assert.False(File.Exists(scriptFile));
            }
            finally
            {
                File.Delete(echo);
            }

            var received = File.ReadAllText(outputFile)
                .Split(',')
                .Select(part => Encoding.UTF8.GetString(Convert.FromBase64String(part)))
                .ToArray();
            Assert.Equal(expected, received);
        }
        finally
        {
            File.Delete(outputFile);
        }
    }
}
