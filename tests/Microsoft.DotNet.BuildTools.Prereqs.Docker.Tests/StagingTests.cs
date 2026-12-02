// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System.Diagnostics;

namespace Microsoft.DotNet.BuildToolsPrereqs.Docker.Tests;

public class StagingTests
{
    [Fact]
    public void StagesAndCleansSharedBuildInputs()
    {
        string root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
        string eng = Path.Combine(root, "eng");
        string context = Path.Combine(root, "src", "image");
        try
        {
            Directory.CreateDirectory(Path.Combine(eng, "common", "cross"));
            Directory.CreateDirectory(Path.Combine(eng, "signing-keys"));
            Directory.CreateDirectory(context);
            File.Copy(Path.Combine(Config.RepoDirectory, "eng", "Stage-EngCommon.ps1"), Path.Combine(eng, "Stage-EngCommon.ps1"));
            File.WriteAllText(Path.Combine(eng, "common", "cross", "script.sh"), "script");
            File.WriteAllText(Path.Combine(eng, "signing-keys", "example.asc"), "key");
            File.WriteAllText(Path.Combine(context, "Dockerfile"),
                "COPY eng/common/cross/ /scripts/\nCOPY signing-keys/example.asc /key.asc\n");

            RunStagingScript(eng);
            Assert.Equal("script", File.ReadAllText(Path.Combine(context, "eng", "common", "cross", "script.sh")));
            Assert.Equal("key", File.ReadAllText(Path.Combine(context, "signing-keys", "example.asc")));

            File.WriteAllText(Path.Combine(eng, "signing-keys", "example.asc"), "updated key");
            RunStagingScript(eng);
            Assert.Equal("updated key", File.ReadAllText(Path.Combine(context, "signing-keys", "example.asc")));

            RunStagingScript(eng, "-Clean");
            Assert.False(Directory.Exists(Path.Combine(context, "eng", "common")));
            Assert.False(Directory.Exists(Path.Combine(context, "signing-keys")));
            Assert.True(File.Exists(Path.Combine(eng, "signing-keys", "example.asc")));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static void RunStagingScript(string eng, params string[] arguments)
    {
        var startInfo = new ProcessStartInfo("pwsh") { RedirectStandardOutput = true, RedirectStandardError = true };
        startInfo.ArgumentList.Add("-NoProfile");
        startInfo.ArgumentList.Add("-File");
        startInfo.ArgumentList.Add(Path.Combine(eng, "Stage-EngCommon.ps1"));
        foreach (string argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using Process process = Process.Start(startInfo)!;
        string output = process.StandardOutput.ReadToEnd();
        string error = process.StandardError.ReadToEnd();
        process.WaitForExit();
        Assert.True(process.ExitCode == 0, $"Staging failed: {output}{Environment.NewLine}{error}");
    }
}
