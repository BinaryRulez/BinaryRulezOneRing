using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using BinaryRulezOneRing.Apps;
using Xunit;

namespace BinaryRulezOneRing.Tests
{
    public class DiscoveryTests
    {
        private const string Repositories = @"[
            { ""name"": ""Split"", ""description"": ""known"", ""fork"": false, ""archived"": false },
            { ""name"": ""BinaryRulezOneRing"", ""description"": null, ""fork"": false, ""archived"": false },
            { ""name"": ""Palantir"", ""description"": ""Sees far"", ""fork"": false, ""archived"": false },
            { ""name"": ""Website"", ""description"": ""No exe"", ""fork"": false, ""archived"": false },
            { ""name"": ""NoChecksum"", ""description"": null, ""fork"": false, ""archived"": false },
            { ""name"": ""Copy"", ""description"": null, ""fork"": true, ""archived"": false },
            { ""name"": ""Old"", ""description"": null, ""fork"": false, ""archived"": true }
        ]";

        private static string Release(params string[] files) =>
            "{ \"tag_name\": \"v2.0.1\", \"assets\": [" + string.Join(",", files.Select(f => "{ \"name\": \"" + f + "\" }")) + "] }";

        private static string Get(string url)
        {
            if (url.Contains("/users/")) return Repositories;
            switch (url.Split('/')[5])
            {
                case "Palantir": return Release("Palantir-2.0.1.exe", "Palantir.exe", "SHA256SUMS.txt");
                case "Website": return Release("Website.zip", "SHA256SUMS.txt");
                case "NoChecksum": return Release("NoChecksum.exe");
                default: throw new InvalidOperationException("Not to be asked: " + url);
            }
        }

        [Fact]
        public void Finds_only_new_projects_with_a_program_to_install()
        {
            var app = Assert.Single(Discovery.Find(new[] { "split" }, Get));
            Assert.False(Discovery.Failed);
            Assert.Equal("Palantir", app.Id);
            Assert.Equal("Palantir.exe", app.Exe);
            Assert.Equal("Sees far", app.Description);
            Assert.True(app.Discovered);
            Assert.EndsWith(@"\Programs\Palantir\Palantir.exe", app.InstalledExe);

            // GitHub does not answer: what was found stays, unless apps.json has it by now.
            Func<string, string> down = url => throw new WebException("limit");
            Assert.Single(Discovery.Find(new[] { "Split" }, down));
            Assert.True(Discovery.Failed);
            Assert.Empty(Discovery.Find(new[] { "Split", "Palantir" }, down));
            Discovery.Find(new[] { "Split" }, Get);
        }
    }
}
