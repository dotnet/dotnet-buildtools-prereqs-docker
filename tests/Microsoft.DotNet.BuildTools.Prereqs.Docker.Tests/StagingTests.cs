// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System.Diagnostics;
using System.Security.Cryptography;

namespace Microsoft.DotNet.BuildToolsPrereqs.Docker.Tests;

public sealed class StagingTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
    private readonly string _eng;
    private readonly string _version;
    private readonly string _context;

    public StagingTests()
    {
        // <root>/eng/                      shared inputs
        // <root>/src/os/1.0/               version directory
        // <root>/src/os/1.0/image/amd64/   Docker build context
        _eng = Path.Combine(_root, "eng");
        _version = Path.Combine(_root, "src", "os", "1.0");
        _context = Path.Combine(_version, "image", "amd64");

        Directory.CreateDirectory(Path.Combine(_eng, "common", "cross"));
        Directory.CreateDirectory(Path.Combine(_eng, "signing-keys"));
        Directory.CreateDirectory(Path.Combine(_version, "signing-keys"));
        Directory.CreateDirectory(_context);
        File.Copy(Path.Combine(Config.RepoDirectory, "eng", "Stage-EngCommon.ps1"), Path.Combine(_eng, "Stage-EngCommon.ps1"));
        File.WriteAllText(Path.Combine(_eng, "common", "cross", "script.sh"), "script");
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void StagesAndCleansSharedBuildInputs()
    {
        string sharedKey = Path.Combine(_eng, "signing-keys", "shared.asc");
        string versionKey = Path.Combine(_version, "signing-keys", "version.asc");
        WriteKey(sharedKey, "shared key");
        WriteKey(Path.Combine(_eng, "signing-keys", "unused.asc"), "unused key");
        WriteKey(versionKey, "version key");
        WriteDockerfile(
            "COPY eng/common/cross/ /scripts/",
            "COPY .signing-keys/shared.asc /shared.asc",
            "COPY --chmod=644 .signing-keys/version.asc /version.asc");

        RunStagingScript();
        Assert.Equal("script", File.ReadAllText(Path.Combine(_context, "eng", "common", "cross", "script.sh")));
        Assert.Equal("shared key", File.ReadAllText(Path.Combine(_context, ".signing-keys", "shared.asc")));
        Assert.Equal("version key", File.ReadAllText(Path.Combine(_context, ".signing-keys", "version.asc")));
        Assert.False(File.Exists(Path.Combine(_context, ".signing-keys", "unused.asc")));

        WriteKey(versionKey, "updated key");
        RunStagingScript();
        Assert.Equal("updated key", File.ReadAllText(Path.Combine(_context, ".signing-keys", "version.asc")));

        RunStagingScript("-Clean");
        Assert.False(Directory.Exists(Path.Combine(_context, "eng", "common")));
        Assert.False(Directory.Exists(Path.Combine(_context, ".signing-keys")));
        Assert.True(File.Exists(sharedKey));
        Assert.True(File.Exists(versionKey));
    }

    [Fact]
    public void NearestSigningKeyWins()
    {
        WriteKey(Path.Combine(_eng, "signing-keys", "key.asc"), "shared key");
        Directory.CreateDirectory(Path.Combine(_root, "src", "os", "signing-keys"));
        WriteKey(Path.Combine(_root, "src", "os", "signing-keys", "key.asc"), "os key");
        WriteKey(Path.Combine(_version, "signing-keys", "key.asc"), "version key");
        WriteDockerfile("COPY .signing-keys/key.asc /key.asc");

        RunStagingScript();
        Assert.Equal("version key", File.ReadAllText(Path.Combine(_context, ".signing-keys", "key.asc")));
    }

    [Theory]
    [InlineData("COPY .signing-keys/missing.asc /key.asc")]
    [InlineData("COPY .signing-keys/ /keys/")]
    [InlineData("COPY .signing-keys/*.asc /keys/")]
    public void FailsForUnresolvableSigningKey(string instruction)
    {
        WriteKey(Path.Combine(_eng, "signing-keys", "key.asc"), "shared key");
        WriteDockerfile(instruction);

        Assert.NotEqual(0, RunStagingScript(expectSuccess: false));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("0000000000000000000000000000000000000000000000000000000000000000  key.asc")]
    public void FailsForKeyThatDoesNotMatchHashFile(string? hashFileContent)
    {
        string key = Path.Combine(_version, "signing-keys", "key.asc");
        File.WriteAllText(key, "version key");
        if (hashFileContent is not null)
        {
            File.WriteAllText(key + ".sha256", hashFileContent + "\n");
        }
        WriteDockerfile("COPY .signing-keys/key.asc /key.asc");

        Assert.NotEqual(0, RunStagingScript(expectSuccess: false));
        Assert.False(File.Exists(Path.Combine(_context, ".signing-keys", "key.asc")));
    }

    // Writes a key and its hash file in the format that "sha256sum" writes
    private static void WriteKey(string path, string content)
    {
        File.WriteAllText(path, content);
        string hash = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)));
        File.WriteAllText(path + ".sha256", $"{hash}  {Path.GetFileName(path)}\n");
    }

    private void WriteDockerfile(params string[] instructions) =>
        File.WriteAllText(Path.Combine(_context, "Dockerfile"), "FROM scratch\n" + string.Join("\n", instructions) + "\n");

    private void RunStagingScript(params string[] arguments) => RunStagingScript(expectSuccess: true, arguments);

    private int RunStagingScript(bool expectSuccess, params string[] arguments)
    {
        var startInfo = new ProcessStartInfo("pwsh") { RedirectStandardOutput = true, RedirectStandardError = true };
        startInfo.ArgumentList.Add("-NoProfile");
        startInfo.ArgumentList.Add("-File");
        startInfo.ArgumentList.Add(Path.Combine(_eng, "Stage-EngCommon.ps1"));
        foreach (string argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using Process process = Process.Start(startInfo)!;
        Task<string> error = process.StandardError.ReadToEndAsync();
        string output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();

        if (expectSuccess)
        {
            Assert.True(process.ExitCode == 0, $"Staging failed: {output}{Environment.NewLine}{error.Result}");
        }

        return process.ExitCode;
    }
}
