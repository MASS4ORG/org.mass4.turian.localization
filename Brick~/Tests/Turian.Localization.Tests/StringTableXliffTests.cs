using System.Xml;
using System.Xml.Linq;

namespace Turian.Localization.Tests;

/// <summary>Tests for XLIFF 2.x import and export of string tables.</summary>
public class StringTableXliffTests
{
    const string Ns22 = "urn:oasis:names:tc:xliff:document:2.2";
    const string Ns20 = "urn:oasis:names:tc:xliff:document:2.0";

    static string Document(string version, string body, string attributes = """srcLang="en" trgLang="de" """) =>
        $"""<xliff xmlns="{(version == "2.2" ? Ns22 : Ns20)}" version="{version}" {attributes}>{body}</xliff>""";

    static StringTableEntry Single(string xml) => Assert.Single(StringTableXliff.Read(xml).Entries);

    /// <summary>Keys, notes, states, spacing and special characters survive a write and read.</summary>
    [Fact]
    public void WrittenTableReadsBack()
    {
        var table = new StringTable("pt-BR");
        table.Add(new StringTableEntry { Key = "menu play.button", Source = "Play", Translation = "Jogar", Note = "Button\nsecond line", State = "final" });
        table.Add(new StringTableEntry { Key = "menu.quit", Source = "Quit" });
        table.Add(new StringTableEntry { Key = "custom", Source = "A", Translation = "B", State = "fuzzy" });
        table.Add(new StringTableEntry { Key = "custom-untranslated", Source = "A", State = "needs-review" });
        table.Add(new StringTableEntry { Key = "empty", Source = "Hi", Translation = string.Empty, Note = string.Empty });
        table.Add(new StringTableEntry { Key = "space", Source = "  lead and trail \n", Translation = " \t x  ", State = "reviewed" });
        table.Add(new StringTableEntry { Key = "special", Source = "\u0001<a & \"b\"> \r\n {n, plural, one {# x} other {# xs}}", Translation = "\u0003ctl \u0003 end 😀 \u0000" });

        var read = StringTableXliff.Read(StringTableXliff.Write(table));

        Assert.Equal("pt-BR", read.Locale);
        Assert.Equal(table.Entries.Select(Describe), read.Entries.Select(Describe));
    }

    static string Describe(StringTableEntry e) => $"{e.Key}|{e.Source}|{e.Translation ?? "<null>"}|{e.Note ?? "<null>"}|{e.State}";

    /// <summary>A state with no valid sub-value or a translated state without target degrades to the plain XLIFF state.</summary>
    [Fact]
    public void UnrepresentableStatesFallBackToXliffStates()
    {
        var table = new StringTable("de");
        table.Add(new StringTableEntry { Key = "a", Source = "A", Translation = "B", State = "two words" });
        table.Add(new StringTableEntry { Key = "b", Source = "A", State = "final" });

        var read = StringTableXliff.Read(StringTableXliff.Write(table));

        Assert.Equal(["translated", "new"], read.Entries.Select(static e => e.State));
    }

    /// <summary>The written document follows the 2.2 element order and uses NMTOKEN unit ids.</summary>
    [Fact]
    public void WrittenDocumentHasSpecOrderAndNmtokenIds()
    {
        var table = new StringTable("de");
        table.Add(new StringTableEntry { Key = "a key.with dots", Source = "S", Translation = "T", Note = "N", State = "weird" });
        table.Add(new StringTableEntry { Key = "b", Source = "S2" });

        var root = XDocument.Parse(StringTableXliff.Write(table, "fr")).Root!;
        XNamespace ns = Ns22;

        Assert.Equal(ns + "xliff", root.Name);
        Assert.Equal(("2.2", "fr", "de"), ((string?)root.Attribute("version"), (string?)root.Attribute("srcLang"), (string?)root.Attribute("trgLang")));
        var file = Assert.Single(root.Elements());
        Assert.Equal("preserve", (string?)file.Attribute(XNamespace.Xml + "space"));
        var units = file.Elements(ns + "unit").ToList();
        Assert.Equal(["u1", "u2"], units.Select(static u => (string?)u.Attribute("id")));
        Assert.All(units, static u => Assert.Matches("^[A-Za-z_][A-Za-z0-9._-]*$", (string?)u.Attribute("id") ?? ""));
        Assert.Equal("a key.with dots", (string?)units[0].Attribute("name"));
        Assert.Equal(["notes", "segment"], units[0].Elements().Select(static e => e.Name.LocalName));
        Assert.Equal(["segment"], units[1].Elements().Select(static e => e.Name.LocalName));
        var segment = units[0].Element(ns + "segment")!;
        Assert.Equal(["source", "target"], segment.Elements().Select(static e => e.Name.LocalName));
        Assert.Equal(("translated", "turian:weird"), ((string?)segment.Attribute("state"), (string?)segment.Attribute("subState")));
        Assert.Equal("initial", (string?)units[1].Element(ns + "segment")!.Attribute("state"));
    }

    /// <summary>Characters invalid in XML are written as cp elements, one per character.</summary>
    [Fact]
    public void InvalidXmlCharactersBecomeCp()
    {
        var table = new StringTable("de");
        table.Add(new StringTableEntry { Key = "k", Source = "\u0001a\u0002" });

        var xml = StringTableXliff.Write(table);

        Assert.Contains("""<cp hex="0001" />""", xml);
        Assert.Contains("""<cp hex="0002" />""", xml);
    }

    /// <summary>An XLIFF 2.2 file with groups, segments, ignorables, codes, marks and modules reads as one entry per unit.</summary>
    [Fact]
    public void ReadsARealisticVersion22File()
    {
        var xml = Document("2.2", """
            <file id="f1" original="menu.json">
              <group id="g1" name="menu">
                <group id="g2">
                  <unit id="1" name="menu.greet">
                    <notes><note category="x">Shown on start</note><note>Keep it short</note></notes>
                    <originalData><data id="d1">{name}</data><data id="d2">&lt;b&gt;</data></originalData>
                    <segment state="translated" subState="turian:fuzzy">
                      <source>Hello <ph id="1" dataRef="d1"/>,<mrk id="m1" type="term"> friend</mrk><sm id="s1"/>!<em startRef="s1"/></source>
                      <target>Hallo <ph id="1" dataRef="d1"/>,<mrk id="m1" type="term"> Freund</mrk><sm id="s1"/>!<em startRef="s1"/></target>
                    </segment>
                    <ignorable><source> | </source></ignorable>
                    <segment state="reviewed">
                      <source><pc id="2" dataRefStart="d2" equivEnd="&lt;/b&gt;">Bye</pc><cp hex="0003"/></source>
                      <target><pc id="2" dataRefStart="d2" equivEnd="&lt;/b&gt;">Tschüss</pc><cp hex="0003"/></target>
                    </segment>
                  </unit>
                </group>
              </group>
              <unit id="2"><segment><source>Only source</source></segment></unit>
            </file>
            """);

        var table = StringTableXliff.Read(xml);

        Assert.Equal("de", table.Locale);
        var entries = table.Entries.ToList();
        Assert.Equal(["menu.greet", "2"], entries.Select(static e => e.Key));
        Assert.Equal("Hello {name}, friend! | <b>Bye</b>\u0003", entries[0].Source);
        Assert.Equal("Hallo {name}, Freund! | <b>Tschüss</b>\u0003", entries[0].Translation);
        Assert.Equal("Shown on start\nKeep it short", entries[0].Note);
        Assert.Equal("fuzzy", entries[0].State);
        Assert.Equal(("Only source", null, "new"), (entries[1].Source, entries[1].Translation, entries[1].State));
    }

    /// <summary>Versions 2.0 and 2.1 share a namespace and read like 2.2.</summary>
    [Theory]
    [InlineData("2.0")]
    [InlineData("2.1")]
    public void ReadsVersions20And21(string version)
    {
        var entry = Single(Document(version, """
            <file id="f"><unit id="u1" name="k"><segment state="final"><source>A</source><target>B</target></segment></unit></file>
            """));

        Assert.Equal(("k", "A", "B", "final"), (entry.Key, entry.Source, entry.Translation, entry.State));
    }

    /// <summary>Metadata, matches and glossary modules with their own source and target elements are ignored.</summary>
    [Fact]
    public void IgnoresModuleElements()
    {
        var xml = $"""
            <xliff xmlns="{Ns22}" xmlns:mtc="urn:oasis:names:tc:xliff:matches:2.0" xmlns:gls="urn:oasis:names:tc:xliff:glossary:2.0"
                   xmlns:mda="urn:oasis:names:tc:xliff:metadata:2.0" version="2.2" srcLang="en" trgLang="de">
              <file id="f"><mda:metadata><mda:metaGroup><mda:meta type="x">y</mda:meta></mda:metaGroup></mda:metadata>
                <unit id="u1" name="k">
                  <mtc:matches><mtc:match id="m"><source>Wrong source</source><target>Wrong target</target></mtc:match></mtc:matches>
                  <gls:glossary><gls:glossEntry><gls:term>t</gls:term></gls:glossEntry></gls:glossary>
                  <segment><source>A</source><target>B</target></segment>
                </unit>
                <mtc:matches><unit id="fake"><segment><source>No</source></segment></unit></mtc:matches>
              </file>
            </xliff>
            """;

        var entry = Single(xml);

        Assert.Equal(("k", "A", "B"), (entry.Key, entry.Source, entry.Translation));
    }

    /// <summary>The translation is null when any segment lacks a target, and a lone ignorable without target adds its source.</summary>
    [Fact]
    public void PartialTargetsMeanNoTranslation()
    {
        var entry = Single(Document("2.2", """
            <file id="f"><unit id="u"><segment><source>A</source><target>B</target></segment>
            <segment><source>C</source></segment></unit></file>
            """));

        Assert.Null(entry.Translation);
        Assert.Equal("AC", entry.Source);
    }

    /// <summary>Whitespace in source and target is kept exactly.</summary>
    [Fact]
    public void KeepsWhitespace() =>
        Assert.Equal(("  A  ", " B\n"), (Single(Document("2.2", "<file id=\"f\"><unit id=\"u\"><segment><source>  A  </source><target> B\n</target></segment></unit></file>")) is { } e ? (e.Source, e.Translation) : default));

    /// <summary>With several segments of different states the least advanced one decides.</summary>
    [Fact]
    public void LeastAdvancedStateWins()
    {
        var entry = Single(Document("2.2", """
            <file id="f"><unit id="u">
              <segment state="final"><source>A</source><target>B</target></segment>
              <segment state="translated"><source>C</source><target>D</target></segment>
            </unit></file>
            """));

        Assert.Equal("translated", entry.State);
    }

    /// <summary>Documents the reader refuses, each with a message that names the problem.</summary>
    [Theory]
    [InlineData("""<xliff xmlns="urn:oasis:names:tc:xliff:document:1.2" version="1.2"><file source-language="en"><body/></file></xliff>""", "1.2")]
    [InlineData("""<xliff xmlns="urn:oasis:names:tc:xliff:document:2.0" version="3.0" srcLang="en"><file id="f"/></xliff>""", "3.0")]
    [InlineData("""<xliff xmlns="urn:oasis:names:tc:xliff:document:2.0" version="2.2" srcLang="en"><file id="f"/></xliff>""", "2.2")]
    [InlineData("""<xliff version="2.0" srcLang="en"><file id="f"/></xliff>""", "2.0")]
    [InlineData("""<xliff xmlns="urn:other" version="2.0" srcLang="en"><file id="f"/></xliff>""", "2.0")]
    [InlineData("""<html xmlns="urn:oasis:names:tc:xliff:document:2.0" version="2.0" srcLang="en"/>""", "html")]
    public void RejectsOtherVersionsAndRoots(string xml, string expected)
    {
        var error = Assert.Throws<InvalidDataException>(() => StringTableXliff.Read(xml));
        Assert.Contains(expected, error.Message);
        Assert.Contains("2.x", error.Message);
    }

    /// <summary>Structural problems throw InvalidDataException.</summary>
    [Theory]
    [InlineData("""<file id="f"/>""", "")]
    [InlineData("", """srcLang="en" """)]
    [InlineData("""<file><unit id="u"><segment><source>A</source></segment></unit></file>""", """srcLang="en" """)]
    [InlineData("""<file id="f"><unit><segment><source>A</source></segment></unit></file>""", """srcLang="en" """)]
    [InlineData("""<file id="f"><unit id="u"/></file>""", """srcLang="en" """)]
    [InlineData("""<file id="f"><unit id="u"><segment><target>B</target></segment></unit></file>""", """srcLang="en" """)]
    [InlineData("""<file id="f"><unit id="u"><segment><source>A</source><target>B</target></segment></unit></file>""", """srcLang="en" """)]
    [InlineData("""<file id="f"><unit id="u"><segment state="done"><source>A</source></segment></unit></file>""", """srcLang="en" """)]
    [InlineData("""<file id="f"><unit id="u"><segment subState="x:y"><source>A</source></segment></unit></file>""", """srcLang="en" """)]
    public void RejectsInvalidStructure(string body, string attributes) =>
        Assert.Throws<InvalidDataException>(() => StringTableXliff.Read(Document("2.2", body, attributes)));

    /// <summary>An inline code with neither original data nor equivalent text is rejected, naming the key and element.</summary>
    [Theory]
    [InlineData("""<ph id="1"/>""", "ph")]
    [InlineData("""<ph id="1" dataRef="missing"/>""", "ph")]
    [InlineData("""<sc id="1"/>""", "sc")]
    [InlineData("""<ec id="1"/>""", "ec")]
    [InlineData("""<pc id="1">x</pc>""", "pc")]
    public void RejectsCodesWithoutData(string code, string element)
    {
        var xml = Document("2.2", $"""<file id="f"><unit id="u" name="greet"><segment><source>Hi {code}</source></segment></unit></file>""");

        var error = Assert.Throws<InvalidDataException>(() => StringTableXliff.Read(xml));

        Assert.Contains("greet", error.Message);
        Assert.Contains($"<{element}>", error.Message);
    }

    /// <summary>A non-empty equivalent text stands in for a code without original data.</summary>
    [Fact]
    public void UsesEquivWhenThereIsNoOriginalData() =>
        Assert.Equal("Hi {n}", Single(Document("2.2", """<file id="f"><unit id="u"><segment><source>Hi <ph id="1" equiv="{n}"/></source></segment></unit></file>""")).Source);

    /// <summary>The same key twice, by name or by id, is rejected naming the key.</summary>
    [Fact]
    public void RejectsRepeatedKeys()
    {
        var xml = Document("2.2", """
            <file id="f"><unit id="a" name="k"><segment><source>A</source></segment></unit>
            <unit id="k"><segment><source>B</source></segment></unit></file>
            """);

        Assert.Contains("'k'", Assert.Throws<InvalidDataException>(() => StringTableXliff.Read(xml)).Message);
    }

    /// <summary>A unit using the plural/gender/select module is rejected with the ICU alternative.</summary>
    [Fact]
    public void RejectsPluralGenderSelectModule()
    {
        var xml = $"""
            <xliff xmlns="{Ns22}" xmlns:pgs="urn:oasis:names:tc:xliff:pgs:1.0" version="2.2" srcLang="en" trgLang="de">
              <file id="f"><unit id="u" name="items" pgs:switch="plural"><segment><source>One</source></segment></unit></file>
            </xliff>
            """;

        var error = Assert.Throws<InvalidDataException>(() => StringTableXliff.Read(xml));

        Assert.Contains("ICU", error.Message);
        Assert.Contains("items", error.Message);
    }

    /// <summary>Document type declarations are refused, so no entity or external resource is ever loaded.</summary>
    [Fact]
    public void RejectsDtd() =>
        Assert.Throws<XmlException>(() => StringTableXliff.Read(
            $"""<!DOCTYPE xliff [<!ENTITY x SYSTEM "file:///etc/passwd">]><xliff xmlns="{Ns22}" version="2.2" srcLang="en"><file id="f"/></xliff>"""));

    /// <summary>XLIFF files are recognised by extension.</summary>
    [Theory]
    [InlineData("a.xliff", true)]
    [InlineData("a.XLF", true)]
    [InlineData("a.l10n.json", false)]
    public void IsFile_MatchesExtensions(string path, bool expected) => Assert.Equal(expected, StringTableXliff.IsFile(path));
}
