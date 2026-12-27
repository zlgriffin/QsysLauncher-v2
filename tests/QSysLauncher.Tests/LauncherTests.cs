using System;
using System.IO;
using System.Linq;
using System.Text;
using Xunit;

namespace QSysLauncher.Tests
{
    public class VersionParserTests
    {
        [Theory]
        [InlineData("Q-SYS Designer 9.13", "9.13")]
        [InlineData("Q-SYS Designer 10.5", "10.5")]
        [InlineData("9.13.1", "9.13.1")]
        [InlineData("9.13.1.0", "9.13.1.0")]
        [InlineData("0.2.7887.20580", "0.2.7887.20580")]
        public void ParsesTheFirstDottedVersion(string text, string expected)
        {
            Assert.Equal(Version.Parse(expected), VersionParser.Parse(text));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("Q-SYS Administrator")]
        [InlineData("Designer 9")]
        [InlineData("99999999999.1")]
        public void ReturnsNullWhenThereIsNoUsableVersion(string? text)
        {
            Assert.Null(VersionParser.Parse(text));
        }
    }

    public class VersionMatcherTests
    {
        private static Version V(string text) => Version.Parse(text);

        [Theory]
        [InlineData("9.13.1.0", "9.13.1")]
        [InlineData("9.13.0.0", "9.13")]
        [InlineData("10.5.0.12", "10.5.2")]
        public void MatchesOnMajorAndMinor(string file, string installed)
        {
            Assert.True(VersionMatcher.Matches(V(file), V(installed)));
        }

        [Theory]
        [InlineData("9.1.2.0", "9.13.1")]  // the substring bug in the previous version
        [InlineData("9.1.2.0", "9.10.0")]
        [InlineData("9.1.0.0", "19.1.0")]
        [InlineData("9.13.0.0", "9.12.1")]
        [InlineData("10.5.0.0", "9.5.0")]
        public void DoesNotMatchADifferentMajorOrMinor(string file, string installed)
        {
            Assert.False(VersionMatcher.Matches(V(file), V(installed)));
        }

        [Fact]
        public void NeverMatchesAnUnknownVersion()
        {
            Assert.False(VersionMatcher.Matches(null, V("9.13")));
            Assert.False(VersionMatcher.Matches(V("9.13"), null));
        }

        [Fact]
        public void FindMatchPicksTheMatchingInstall()
        {
            var installs = new[]
            {
                new DesignerInstall("Q-SYS Designer 9.4", V("9.4.1"), @"C:\a\Q-Sys Designer.exe"),
                new DesignerInstall("Q-SYS Designer 9.10", V("9.10.2"), @"C:\b\Q-Sys Designer.exe"),
                new DesignerInstall("Q-SYS Designer 9.13", V("9.13.1"), @"C:\c\Q-Sys Designer.exe"),
            };

            Assert.Same(installs[1], VersionMatcher.FindMatch(V("9.10.0.0"), installs));
            Assert.Null(VersionMatcher.FindMatch(V("9.1.2.0"), installs));
            Assert.Null(VersionMatcher.FindMatch(null, installs));
        }
    }

    public class DesignFileTests
    {
        private static readonly Encoding Latin1 = Encoding.GetEncoding(28591);

        // The start of a real design file: a .NET serialization header naming the assembly
        private static byte[] Header(string assembly)
        {
            var prefix = new byte[] { 0x00, 0x01, 0x00, 0x00, 0x00, 0xFF, 0xFF, 0xFF, 0xFF, 0x01, 0x00, 0x00, 0x00,
                                      0x00, 0x00, 0x00, 0x00, 0x0C, 0x02, 0x00, 0x00, 0x00, (byte)assembly.Length };
            return prefix.Concat(Latin1.GetBytes(assembly)).Concat(new byte[] { 0x05, 0x01, 0x00 }).ToArray();
        }

        [Theory]
        [InlineData("9.13.1.0")]
        [InlineData("10.0.2.0")]
        [InlineData("7.2.1.0")]
        public void ReadsTheDesignerVersionFromTheHeader(string version)
        {
            byte[] bytes = Header("Q-Sys Designer, Version=" + version + ", Culture=neutral, PublicKeyToken=null");
            Assert.Equal(Version.Parse(version), DesignFile.ParseHeader(bytes, bytes.Length));
        }

        [Fact]
        public void PrefersTheDesignerAssemblyOverOtherVersions()
        {
            byte[] bytes = Header("mscorlib, Version=4.0.0.0 ... Q-Sys Designer, Version=9.12.1.0, Culture=neutral");
            Assert.Equal(new Version(9, 12, 1, 0), DesignFile.ParseHeader(bytes, bytes.Length));
        }

        [Fact]
        public void ReturnsNullWhenTheHeaderHasNoVersion()
        {
            byte[] bytes = Latin1.GetBytes("this is not a design file");
            Assert.Null(DesignFile.ParseHeader(bytes, bytes.Length));
        }

        [Fact]
        public void ReadsOnlyTheStartOfALargeFile()
        {
            string path = Path.GetTempFileName();
            try
            {
                byte[] header = Header("Q-Sys Designer, Version=9.4.1.0, Culture=neutral");
                // A second, different version far beyond the header must be ignored
                byte[] tail = Latin1.GetBytes(new string(' ', 100000) + "Q-Sys Designer, Version=1.2.3.4");
                File.WriteAllBytes(path, header.Concat(tail).ToArray());

                Assert.Equal(new Version(9, 4, 1, 0), DesignFile.ReadVersion(path));
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void ThrowsWhenTheFileIsMissing()
        {
            string missing = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".qsys");
            Assert.ThrowsAny<IOException>(() => DesignFile.ReadVersion(missing));
        }
    }

    public class CommandLineTests
    {
        [Theory]
        [InlineData(@"C:\Designs\Room.qsys")]
        [InlineData(@"C:\Designs\ROOM.QSYS")]
        [InlineData(@"C:\Designs\My Room.Qsys")]
        public void FindsADesignFileInAnyLetterCase(string path)
        {
            Assert.Equal(path, CommandLine.GetDesignFile(new[] { path }));
        }

        [Fact]
        public void FindsTheDesignFileAmongOtherArguments()
        {
            Assert.Equal(@"C:\Designs\Room.qsys",
                CommandLine.GetDesignFile(new[] { "--verbose", @"C:\Designs\Room.qsys", "other" }));
        }

        [Theory]
        [InlineData("--file", @"C:\Designs\Backup.bak")]
        public void AcceptsTheFileOptionAsTwoArguments(string option, string path)
        {
            Assert.Equal(path, CommandLine.GetDesignFile(new[] { option, path }));
        }

        [Fact]
        public void AcceptsTheFileOptionWithAnEqualsSign()
        {
            Assert.Equal(@"C:\Designs\Room.qsys", CommandLine.GetDesignFile(new[] { @"--file=C:\Designs\Room.qsys" }));
        }

        [Fact]
        public void ResolvesARelativePath()
        {
            string? result = CommandLine.GetDesignFile(new[] { "Room.qsys" });
            Assert.Equal(Path.Combine(Environment.CurrentDirectory, "Room.qsys"), result);
        }

        [Theory]
        [InlineData()]
        [InlineData("--file")]
        [InlineData(@"C:\Designs\Room.txt")]
        [InlineData("qsys")]
        [InlineData("bad<>|name.qsys\"")]
        public void ReturnsNullOrLeavesInvalidInputWithoutThrowing(params string[] args)
        {
            // Must never throw; only a real .qsys argument yields a file
            string? result = CommandLine.GetDesignFile(args);
            if (!args.Any(a => a.Contains(".qsys"))) Assert.Null(result);
        }
    }

    public class DesignerLocatorTests
    {
        private static DesignerInstall Install(string name, string? version, string exe) =>
            new DesignerInstall(name, version == null ? null : Version.Parse(version), exe);

        [Fact]
        public void SortsByVersionNumberNotByText()
        {
            var merged = DesignerLocator.Merge(new[]
            {
                Install("Q-SYS Designer 10.5", "10.5.2", @"C:\QSC\10.5\Q-Sys Designer.exe"),
                Install("Q-SYS Designer 9.13", "9.13.1", @"C:\QSC\9.13\Q-Sys Designer.exe"),
                Install("Q-SYS Designer 9.4", "9.4.1", @"C:\QSC\9.4\Q-Sys Designer.exe"),
            });

            Assert.Equal(new[] { "Q-SYS Designer 9.4", "Q-SYS Designer 9.13", "Q-SYS Designer 10.5" },
                merged.Select(i => i.Name));
        }

        [Fact]
        public void RemovesDuplicatesOfTheSameExecutableKeepingTheFirst()
        {
            var merged = DesignerLocator.Merge(new[]
            {
                Install("Q-SYS Designer 9.13", "9.13.1", @"C:\Program Files\QSC\Q-SYS Designer 9.13\Q-Sys Designer.exe"),
                Install("Q-SYS Designer 9.13", "9.13.1", @"c:\program files\qsc\q-sys designer 9.13\Q-SYS DESIGNER.EXE"),
                Install("Q-SYS Designer 9.13", "9.13", @"C:\Program Files\QSC\Q-SYS Designer 9.13\.\Q-Sys Designer.exe"),
            });

            Assert.Single(merged);
            Assert.Equal(new Version(9, 13, 1), merged[0].Version);
        }

        [Fact]
        public void PutsInstallsWithAnUnknownVersionFirst()
        {
            var merged = DesignerLocator.Merge(new[]
            {
                Install("Q-SYS Designer 9.13", "9.13.1", @"C:\a\Q-Sys Designer.exe"),
                Install("Q-SYS Designer Beta", null, @"C:\b\Q-Sys Designer.exe"),
            });

            Assert.Equal("Q-SYS Designer Beta", merged[0].Name);
        }

        [Fact]
        public void FindAllOnlyReturnsExecutablesThatExist()
        {
            // Runs against this computer: whatever is found must be real and in version order
            var installs = DesignerLocator.FindAll();

            Assert.All(installs, i => Assert.True(File.Exists(i.ExePath), i.ExePath));
            Assert.Equal(installs.OrderBy(i => i.Version ?? new Version(0, 0)).Select(i => i.ExePath),
                installs.Select(i => i.ExePath));
        }
    }

    public class DesignerLauncherTests
    {
        [Fact]
        public void QuotesTheDesignFileSoSpacesSurvive()
        {
            Assert.Equal("\"C:\\My Designs\\Big Room.qsys\"",
                DesignerLauncher.BuildArguments(@"C:\My Designs\Big Room.qsys"));
        }

        [Fact]
        public void PassesNoArgumentsWithoutADesignFile()
        {
            Assert.Equal(string.Empty, DesignerLauncher.BuildArguments(null));
        }

        [Fact]
        public void RefusesToLaunchWhenDesignerIsMissing()
        {
            var install = new DesignerInstall("Q-SYS Designer 1.0", new Version(1, 0), @"C:\does-not-exist\Q-Sys Designer.exe");
            Assert.Throws<FileNotFoundException>(() => DesignerLauncher.Launch(install, null));
        }

        [Fact]
        public void RefusesToLaunchWhenTheDesignFileIsMissing()
        {
            // Any existing executable stands in for Designer; the missing file is checked before starting it
            var install = new DesignerInstall("stand-in", null, Path.Combine(Environment.SystemDirectory, "cmd.exe"));
            string missing = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".qsys");
            Assert.Throws<FileNotFoundException>(() => DesignerLauncher.Launch(install, missing));
        }
    }
}
