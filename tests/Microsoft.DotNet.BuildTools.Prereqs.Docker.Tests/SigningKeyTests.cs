// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace Microsoft.DotNet.BuildToolsPrereqs.Docker.Tests;

/// <summary>
/// Validates the signing keys (trust anchors) that are checked in to the repository.
/// Run on demand with: ./run-tests.ps1 -OptionalArgs '--filter-class','*SigningKeyTests'
/// </summary>
public class SigningKeyTests
{
    private const string KeysDirectoryName = "signing-keys";
    private const string StagedKeysDirectoryName = ".signing-keys";
    private const string HashExtension = ".sha256";

    // Matches a download of a key file; detached signatures of an archive (e.g. foo.tar.xz.asc) are not keys.
    private static readonly Regex s_keyDownloadRegex = new(
        @"(curl|wget)\b[^|;&]*https?://\S*(?<!\.tar\.\w+)(?<!\.tgz)(?<!\.txt)\.(asc|gpg|key|pub)\b");

    [Fact]
    public void KeysAreInSigningKeysDirectories()
    {
        string[] misplaced = GetRepoFiles("*.asc")
            .Where(key => Path.GetFileName(Path.GetDirectoryName(key)) != KeysDirectoryName)
            .ToArray();

        Assert.True(misplaced.Length == 0,
            $"The following signing keys are not in a {KeysDirectoryName} directory:{Environment.NewLine}" +
            string.Join(Environment.NewLine, misplaced));
    }

    [Fact]
    public void KeysMatchHashFiles()
    {
        List<string> failures = [];

        foreach (string key in GetSigningKeyPaths())
        {
            string keyFile = Path.Combine(Config.RepoDirectory, key);
            string hashFile = keyFile + HashExtension;
            if (!File.Exists(hashFile))
            {
                failures.Add($"{key}: {Path.GetFileName(hashFile)} is missing");
                continue;
            }

            // The same format that "sha256sum" writes and "sha256sum -c" reads
            string expected = $"{Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(keyFile)))}  {Path.GetFileName(keyFile)}";
            string actual = File.ReadAllText(hashFile).TrimEnd();
            if (actual != expected)
            {
                failures.Add($"{key}: {Path.GetFileName(hashFile)} contains '{actual}' but expected '{expected}'");
            }
        }

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    [Fact]
    public void HashFilesHaveKeys()
    {
        string[] orphaned = GetRepoFiles("*.asc" + HashExtension)
            .Where(file => !File.Exists(Path.Combine(Config.RepoDirectory, file)[..^HashExtension.Length]))
            .ToArray();

        Assert.True(orphaned.Length == 0,
            $"The following hash files do not have a signing key:{Environment.NewLine}" +
            string.Join(Environment.NewLine, orphaned));
    }

    [Fact]
    public void DockerfilesDoNotDownloadKeys()
    {
        string[] offenders = Directory.GetFiles(Config.SrcDirectory, "Dockerfile", SearchOption.AllDirectories)
            .Where(dockerfile => File.ReadLines(dockerfile).Any(line => s_keyDownloadRegex.IsMatch(line)))
            .Select(ToRepoPath)
            .ToArray();

        Assert.True(offenders.Length == 0,
            "The following Dockerfiles download a signing key. Add the key to the repository instead " +
            $"(see eng/signing-keys/README.md):{Environment.NewLine}" +
            string.Join(Environment.NewLine, offenders));
    }

    /// <summary>
    /// Gets the repo-relative paths of the checked-in signing keys.
    /// </summary>
    internal static IEnumerable<string> GetSigningKeyPaths() => GetRepoFiles("*.asc");

    private static IEnumerable<string> GetRepoFiles(string searchPattern) =>
        Directory.GetFiles(Config.SrcDirectory, searchPattern, SearchOption.AllDirectories)
            .Concat(Directory.GetFiles(Path.Combine(Config.RepoDirectory, "eng", KeysDirectoryName), searchPattern))
            .Select(ToRepoPath)
            // Exclude the copies that eng/Stage-EngCommon.ps1 stages into Docker build contexts
            .Where(path => !path.Contains($"/{StagedKeysDirectoryName}/"))
            .Order();

    private static string ToRepoPath(string fullPath) =>
        Path.GetRelativePath(Config.RepoDirectory, fullPath).Replace('\\', '/');
}
