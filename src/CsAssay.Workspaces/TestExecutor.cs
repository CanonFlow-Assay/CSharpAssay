using System.Collections.Immutable;
using System.Diagnostics;
using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using CsAssay.Domain;

namespace CsAssay.Workspaces;

public sealed record TestExecutionResult(
    ImmutableArray<TestRunEvidence> Tests,
    ImmutableArray<MissingEvidence> Missing,
    ImmutableArray<EvaluationFailure> Failures);

public static class TestExecutor
{
    private const string TrxNamespace =
        "http://microsoft.com/schemas/VisualStudio/TeamTest/2010";

    public static async Task<TestExecutionResult> ExecuteAsync(
        string rootPath,
        Presence<string> policyPath,
        ImmutableArray<TestRequirement> requirements,
        bool isAuthoritative,
        bool executeTests,
        bool prerequisitesComplete,
        CancellationToken cancellationToken)
    {
        var tests = ImmutableArray.CreateBuilder<TestRunEvidence>();
        var missing = ImmutableArray.CreateBuilder<MissingEvidence>();
        var failures = ImmutableArray.CreateBuilder<EvaluationFailure>();
        var policyDirectory = policyPath switch
        {
            Presence<string>.Present present =>
                Path.GetDirectoryName(present.Value) ?? rootPath,
            _ => rootPath
        };

        foreach (var requirement in requirements.OrderBy(
                     item => item.Input,
                     StringComparer.Ordinal))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!isAuthoritative)
            {
                tests.Add(NotRun(requirement));
                continue;
            }

            if (!executeTests)
            {
                tests.Add(NotRun(requirement));
                missing.Add(new MissingEvidence(
                    "CSASSAY-REQUIRED-TESTS-NOT-RUN",
                    "Authoritative verification did not execute required tests.",
                    requirement.Input,
                    string.Empty));
                continue;
            }

            if (!prerequisitesComplete)
            {
                tests.Add(NotRun(requirement));
                continue;
            }

            var inputPath = Path.GetFullPath(
                Path.Combine(
                    policyDirectory,
                    requirement.Input.Replace(
                        '/',
                        Path.DirectorySeparatorChar)));
            if (!File.Exists(inputPath))
            {
                tests.Add(NotRun(requirement));
                failures.Add(new EvaluationFailure(
                    "CSASSAY-TEST-INPUT-MISSING",
                    "Required test input does not exist: " + requirement.Input,
                    "test-runner",
                    Presence.Missing<string>()));
                continue;
            }

            var execution = await ExecuteOneAsync(
                requirement,
                inputPath,
                cancellationToken).ConfigureAwait(false);
            tests.Add(execution.Evidence);
            if (execution.Failure is
                Presence<EvaluationFailure>.Present failure)
            {
                failures.Add(failure.Value);
            }

            if (execution.Missing is Presence<MissingEvidence>.Present gap)
            {
                missing.Add(gap.Value);
            }
        }

        return new TestExecutionResult(
            tests.ToImmutable(),
            missing.ToImmutable(),
            failures.ToImmutable());
    }

    private static async Task<SingleTestExecution> ExecuteOneAsync(
        TestRequirement requirement,
        string inputPath,
        CancellationToken cancellationToken)
    {
        var tempDirectory = Path.Combine(
            Path.GetTempPath(),
            "csassay-tests-" + Guid.NewGuid().ToString("N"));
        var reportPath = Path.Combine(tempDirectory, "results.trx");
        Directory.CreateDirectory(tempDirectory);

        Presence<Process> process = Presence.Missing<Process>();
        try
        {
            var activeProcess = new Process
            {
                StartInfo = CreateStartInfo(
                    requirement,
                    inputPath,
                    tempDirectory)
            };
            process = Presence.Of(activeProcess);
            if (!activeProcess.Start())
            {
                return FailedExecution(
                    requirement,
                    "CSASSAY-TEST-RUNNER-START",
                    "The dotnet test process did not start.");
            }

            var standardOutput = activeProcess.StandardOutput.ReadToEndAsync(
                cancellationToken);
            var standardError = activeProcess.StandardError.ReadToEndAsync(
                cancellationToken);
            await activeProcess.WaitForExitAsync(cancellationToken)
                .ConfigureAwait(false);
            await Task.WhenAll(standardOutput, standardError)
                .ConfigureAwait(false);

            if (!File.Exists(reportPath))
            {
                return FailedExecution(
                    requirement,
                    "CSASSAY-TEST-EVIDENCE-MISSING",
                    "dotnet test produced no TRX evidence (exit " +
                        activeProcess.ExitCode.ToString(
                            CultureInfo.InvariantCulture) +
                        ").");
            }

            TestRunEvidence evidence;
            try
            {
                evidence = ParseTrx(
                    reportPath,
                    requirement,
                    activeProcess.ExitCode);
            }
            catch (Exception exception) when (
                exception is InvalidDataException or
                XmlException or
                IOException or
                UnauthorizedAccessException)
            {
                return FailedExecution(
                    requirement,
                    "CSASSAY-TEST-EVIDENCE-INVALID",
                    exception.Message);
            }

            if (evidence.Failed == 0 && activeProcess.ExitCode != 0)
            {
                return new SingleTestExecution(
                    evidence with { Outcome = TestRunOutcome.NotRun },
                    Presence.Missing<MissingEvidence>(),
                    Presence.Of(new EvaluationFailure(
                        "CSASSAY-TEST-RUN-FAILED",
                        "dotnet test failed before reporting a failed test (exit " +
                            activeProcess.ExitCode.ToString(
                                CultureInfo.InvariantCulture) + ").",
                        requirement.Input,
                        Presence.Missing<string>())));
            }

            var incomplete = evidence.Total <
                requirement.MinimumExpectedTests
                ? Presence.Of(new MissingEvidence(
                    "CSASSAY-TEST-COUNT-INCOMPLETE",
                    "Required test evidence contains " +
                        evidence.Total.ToString(CultureInfo.InvariantCulture) +
                        " tests; policy requires at least " +
                        requirement.MinimumExpectedTests.ToString(
                            CultureInfo.InvariantCulture) + ".",
                    requirement.Input,
                    string.Empty))
                : Presence.Missing<MissingEvidence>();
            return new SingleTestExecution(
                evidence,
                incomplete,
                Presence.Missing<EvaluationFailure>());
        }
        catch (OperationCanceledException)
        {
            if (process is Presence<Process>.Present running)
            {
                _ = TryTerminate(running.Value);
            }

            throw;
        }
        catch (Exception exception) when (
            exception is InvalidOperationException or
                System.ComponentModel.Win32Exception or
                IOException or
                UnauthorizedAccessException)
        {
            return FailedExecution(
                requirement,
                "CSASSAY-TEST-RUNNER-FAILURE",
                exception.Message);
        }
        finally
        {
            if (process is Presence<Process>.Present running)
            {
                running.Value.Dispose();
            }

            _ = TryDeleteDirectory(tempDirectory);
        }
    }

    public static TestRunEvidence ParseTrx(
        string reportPath,
        TestRequirement requirement,
        int exitCode)
    {
        var document = XDocument.Load(
            reportPath,
            LoadOptions.None);
        XNamespace trx = TrxNamespace;
        var counters = document
            .Root?
            .Element(trx + "ResultSummary")?
            .Element(trx + "Counters") ??
            throw new InvalidDataException(
                "TRX evidence has no ResultSummary/Counters element.");
        var total = ReadCounter(counters, "total");
        var passed = ReadCounter(counters, "passed");
        var failed = ReadCounter(counters, "failed");
        var skipped = ReadCounter(counters, "notExecuted");

        var results = document.Root?.Element(trx + "Results")?.Elements(trx + "UnitTestResult").ToArray()
            ?? throw new InvalidDataException("TRX evidence has no individual test results.");
        var executionIds = results.Select(result => (string?)result.Attribute("executionId") ?? string.Empty).ToArray();
        if ((long)passed + failed + skipped != total || results.Length != total ||
            results.Any(result => string.IsNullOrWhiteSpace((string?)result.Attribute("testName"))) ||
            executionIds.Any(string.IsNullOrWhiteSpace) || executionIds.Distinct(StringComparer.Ordinal).Count() != total ||
            results.Count(result => (string?)result.Attribute("outcome") == "Passed") != passed ||
            results.Count(result => (string?)result.Attribute("outcome") == "Failed") != failed ||
            results.Count(result => (string?)result.Attribute("outcome") == "NotExecuted") != skipped ||
            (exitCode == 0 && failed > 0))
        {
            throw new InvalidDataException("TRX counters, individual executions or process status contradict each other.");
        }
        foreach (var name in new[] { "error", "timeout", "aborted", "inconclusive", "passedButRunAborted", "notRunnable", "disconnected", "warning", "inProgress", "pending" })
        {
            if (counters.Attribute(name) is not null && ReadCounter(counters, name) != 0)
            {
                throw new InvalidDataException("TRX reports incomplete or invalid execution: " + name + ".");
            }
        }

        // Capture only structured failed-test names/messages, never unrelated process
        // output, environment, runUser, StdOut/StdErr or stack traces.
        const int maximumDetails = 20;
        const int maximumNameLength = 1024;
        const int maximumMessageLength = 4096;
        var failedResults = results.Where(result => (string?)result.Attribute("outcome") == "Failed")
            .OrderBy(result => (string)result.Attribute("testName")!, StringComparer.Ordinal)
            .ThenBy(result => result.Element(trx + "Output")?.Element(trx + "ErrorInfo")?.Element(trx + "Message")?.Value ?? string.Empty,
                StringComparer.Ordinal).ToArray();
        var truncated = failedResults.Length > maximumDetails;
        string Bounded(string value, int limit)
        {
            if (value.Length <= limit) return value;
            truncated = true;
            // Avoid cutting a UTF-16 surrogate pair in half.
            var length = char.IsHighSurrogate(value[limit - 1]) ? limit - 1 : limit;
            return value[..length];
        }
        var details = failedResults.Take(maximumDetails).Select(result => new TestFailureDetail(
            Bounded((string)result.Attribute("testName")!, maximumNameLength),
            Bounded(result.Element(trx + "Output")?.Element(trx + "ErrorInfo")?.Element(trx + "Message")?.Value ?? string.Empty,
                maximumMessageLength))).ToImmutableArray();

        return new TestRunEvidence(
            requirement.Input,
            requirement.Configuration,
            Required: true,
            failed > 0
                ? TestRunOutcome.Failed
                : total == 0 || skipped > 0 ? TestRunOutcome.NotRun : TestRunOutcome.Passed,
            exitCode,
            total,
            passed,
            failed,
            skipped)
        {
            FailureDetails = details,
            FailureDetailsTruncated = truncated
        };
    }

    private static ProcessStartInfo CreateStartInfo(
        TestRequirement requirement,
        string inputPath,
        string resultsDirectory)
    {
        var dotnetHost = Environment.GetEnvironmentVariable("DOTNET_HOST_PATH");
        var testDirectory = Path.GetDirectoryName(Path.GetFullPath(inputPath)) ??
            Directory.GetCurrentDirectory();
        var workingDirectory = TestWorkingDirectory(testDirectory);
        var startInfo = new ProcessStartInfo(
            string.IsNullOrWhiteSpace(dotnetHost) ? "dotnet" : dotnetHost)
        {
            WorkingDirectory = workingDirectory,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        startInfo.ArgumentList.Add("test");
        startInfo.ArgumentList.Add(inputPath);
        startInfo.ArgumentList.Add("--no-restore");
        startInfo.ArgumentList.Add("--configuration");
        startInfo.ArgumentList.Add(requirement.Configuration);
        if (requirement.NoBuild)
        {
            startInfo.ArgumentList.Add("--no-build");
        }

        startInfo.ArgumentList.Add("--results-directory");
        startInfo.ArgumentList.Add(resultsDirectory);
        startInfo.ArgumentList.Add("--report-xunit-trx");
        startInfo.ArgumentList.Add("--report-xunit-trx-filename");
        startInfo.ArgumentList.Add("results.trx");
        return startInfo;
    }

    private static string TestWorkingDirectory(string startDirectory)
    {
        for (var dir = new DirectoryInfo(startDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "global.json")))
            {
                return dir.FullName;
            }
        }

        return startDirectory;
    }

    private static int ReadCounter(XElement counters, string name)
    {
        var text = counters.Attribute(name)?.Value ??
            throw new InvalidDataException(
                "TRX evidence is missing the " + name + " counter.");
        return int.TryParse(
            text,
            NumberStyles.None,
            CultureInfo.InvariantCulture,
            out var value)
            ? value
            : throw new InvalidDataException(
                "TRX evidence has an invalid " + name + " counter.");
    }

    private static bool TryTerminate(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }

            return true;
        }
        catch (Exception exception) when (
            exception is InvalidOperationException or
            System.ComponentModel.Win32Exception or
            NotSupportedException)
        {
            return false;
        }
    }

    private static bool TryDeleteDirectory(string path)
    {
        try
        {
            Directory.Delete(path, recursive: true);
            return true;
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static TestRunEvidence NotRun(TestRequirement requirement) => new(
        requirement.Input,
        requirement.Configuration,
        Required: true,
        TestRunOutcome.NotRun,
        ExitCode: -1,
        Total: 0,
        Passed: 0,
        Failed: 0,
        Skipped: 0);

    private static SingleTestExecution FailedExecution(
        TestRequirement requirement,
        string code,
        string message) => new(
        NotRun(requirement),
        Presence.Missing<MissingEvidence>(),
        Presence.Of(new EvaluationFailure(
            code,
            message,
            requirement.Input,
            Presence.Missing<string>())));

    private sealed record SingleTestExecution(
        TestRunEvidence Evidence,
        Presence<MissingEvidence> Missing,
        Presence<EvaluationFailure> Failure);
}
