using Foreword.Domain.Reading;
using Xunit;

namespace Foreword.Tests.Reading;

/// <summary>The source texts' lines, as STEPBible (CC BY 4.0, STEPBible.org) writes them, and the grammar under a word.</summary>
public sealed class InterlinearTextTests
{
    private static string Hebrew(string reference, string word, string sound, string english, string grammar, string expanded) =>
        string.Join('\t', reference, word, sound, english, "", grammar, "", "", "", "", "", expanded, "", "", "", "", "");

    private static string Greek(string reference, string word, string english, string grammar, string dictionary) => string.Join('\t', reference, word, english, grammar, dictionary, "NA28");

    [Fact]
    public void AHebrewWordKeepsItsPointsAndLosesItsChantingMarks()
    {
        var read = StepBible.Read(Hebrew("Gen.1.1#01=L", "בְּ/רֵאשִׁ֖ית", "be./re.Shit", "in/ beginning", "HR/Ncfsa", "H9003=ב=in/{H7225G=רֵאשִׁית=: beginning»first:1_beginning}"));

        Assert.Equal((0, 1, 1), (read!.Book, read.Chapter, read.Verse));
        Assert.Equal(new InterlinearWord("בְּרֵאשִׁית", "bereshit", "in beginning", "רֵאשִׁית", "noun fs"), read.Word);
    }

    [Fact]
    public void AWordJoinedToTheNextKeepsItsHyphenAndTheVersesEndMarkGoes()
    {
        Assert.Equal("עַל־", StepBible.Read(Hebrew("Gen.1.2#06=L", "עַל\\־", "'al-", "[was] over", "HR", "{H5921A=עַל=upon}\\H9014=־=link"))!.Word.Text);
        var last = StepBible.Read(Hebrew("Gen.1.1#07=L", "הָ/אָֽרֶץ\\׃", "ha./'A.retz", "the/ earth", "HTd/Ncfsa", "H9009=ה=the/{H0776G=אֶ֫רֶץ=: country}\\H9016=׃=verseEnd"))!.Word;
        Assert.Equal(("הָאָרֶץ", "ha’aretz", "the earth", "אֶרֶץ"), (last.Text, last.Sound, last.English, last.Lemma));
    }

    [Fact]
    public void TheObjectMarkerSaysWhatItIs()
    {
        var read = StepBible.Read(Hebrew("Gen.1.1#06=L", "וְ/אֵ֥ת", "ve./'Et", "and/ <obj.>", "HC/To", "H9002=ו=and/{H0853=אֵת=[Obj.]}"))!.Word;

        Assert.Equal(("and (obj.)", "object"), (read.English, read.Grammar));
    }

    [Fact]
    public void APsalmsTitleIsPartOfItsFirstVerse() =>
        Assert.Equal((18, 3, 1), StepBible.Read(Hebrew("Psa.3.0(3.1)#01=L", "מִזְמוֹר", "miz.mor", "a psalm", "HNcmsa", "{H4210=מִזְמוֹר=melody}")) is { } read ? (read.Book, read.Chapter, read.Verse) : default);

    [Theory]
    [InlineData("Gen.4.8#0501=X")] // in the Septuagint alone
    [InlineData("nothing to read")]
    [InlineData("# Gen.1.1")]
    public void WhatIsNotOfTheHebrewTextIsPassedOver(string reference) =>
        Assert.Null(StepBible.Read(Hebrew(reference, "נֵלְכָה", "ne.le.Khah", "let us go", "HVqi1cp", "{H1980G=הָלַךְ=to go}")));

    [Fact]
    public void AWordWrittenAndNotReadIsPassedOver() =>
        Assert.Null(StepBible.Read(Hebrew("Rut.3.12#05=Q(K)", "", "", "[ ]", "", "")));

    [Fact]
    public void AGreekWordIsReadWithItsSoundApart()
    {
        var read = StepBible.Read(Greek("Jhn.1.1#05=NKO", "λόγος, (logos)", "Word,", "G3056=N-NSM", "λόγος=word"))!;

        Assert.Equal((42, 1, 1), (read.Book, read.Chapter, read.Verse));
        Assert.Equal(new InterlinearWord("λόγος,", "logos", "Word,", "λόγος", "noun nom sm"), read.Word);
    }

    [Theory]
    [InlineData("NA28+NA27+Tyn+SBL+WH+Treg+TR+Byz", true)]
    [InlineData("NA28+NA27+Tyn+WH+Treg+TR+Byz", true)] // the ending of Mark, which it prints in double brackets
    [InlineData("TR+Byz", false)]
    public void OnlyTheStandardEditionsWordsAreKept(string editions, bool kept) =>
        Assert.Equal(kept, StepBible.Read(Greek("Mat.15.6{15.5}#02=KO", "δὲ (de)", "then", "G1161=CONJ", "δέ=but").Replace("NA28", editions, StringComparison.Ordinal)) is not null);

    [Theory]
    [InlineData("HVqp3ms", "qal perf 3ms")]
    [InlineData("Hc/Vqw3ms", "qal impf 3ms")]
    [InlineData("HVprfsa", "piel part fs")]
    [InlineData("HVqsmsc", "qal pass part ms constr")]
    [InlineData("HR/Vqcc", "qal inf constr")]
    [InlineData("HVqaa", "qal inf abs")]
    [InlineData("HVhv2ms/Sp3ms", "hiphil impv 2ms")]
    [InlineData("HC/Vqu3ms", "qal impf 3ms")]
    [InlineData("AVhp3ms", "haphel perf 3ms")]
    [InlineData("HNcmpc", "noun mp constr")]
    [InlineData("HNpm", "name")]
    [InlineData("HAamsa", "adj ms")]
    [InlineData("HAcmsc", "number ms constr")]
    [InlineData("HPp3ms", "pronoun 3ms")]
    [InlineData("HPi", "question")]
    [InlineData("HTn", "negative")]
    [InlineData("HD", "adv")]
    [InlineData("", "")]
    [InlineData("HZz", "")]
    public void HebrewGrammarIsSaidShortly(string code, string said) => Assert.Equal(said, HebrewGrammar.Say(code));

    [Theory]
    [InlineData("V-IAI-3S", "impf act 3s")]
    [InlineData("V-2AAI-3P", "aor act 3p")]
    [InlineData("V-PAP-NSM", "pres act part nom sm")]
    [InlineData("V-2RAP-GPM", "perf act part gen pm")]
    [InlineData("V-AAN", "aor act inf")]
    [InlineData("V-PAM-2P", "pres act impv 2p")]
    [InlineData("V-APS-3S", "aor pass subj 3s")]
    [InlineData("N-GSM-P", "noun gen sm")]
    [InlineData("N-PRI", "name")]
    [InlineData("A-NSM-C", "adj nom sm")]
    [InlineData("A-NUI", "number")]
    [InlineData("T-GPM", "art. gen pm")]
    [InlineData("P-1GS", "pronoun gen 1s")]
    [InlineData("P-GSM", "pronoun gen sm")]
    [InlineData("F-3ASM", "pronoun acc 3sm")]
    [InlineData("PREP", "prep")]
    [InlineData("CONJ-N", "conj")]
    [InlineData("PRT-N", "particle")]
    // The Septuagint's own way of writing the same.
    [InlineData("V.AAI3S", "aor act 3s")]
    [InlineData("V.PAPNSM", "pres act part nom sm")]
    [InlineData("V.AAN", "aor act inf")]
    [InlineData("V.AAD2S", "aor act impv 2s")]
    [InlineData("RA.NSM", "art. nom sm")]
    [InlineData("RP.GS", "pronoun gen s")]
    [InlineData("N.DSF", "noun dat sf")]
    [InlineData("N", "name")]
    [InlineData("P", "prep")]
    [InlineData("C", "conj")]
    [InlineData("X", "particle")]
    [InlineData("M", "number")]
    [InlineData("", "")]
    public void GreekGrammarIsSaidShortly(string code, string said) => Assert.Equal(said, GreekGrammar.Say(code));

    [Fact]
    public void AVerseHasLinesEnoughForItsTranslation()
    {
        static InterlinearVerse Of(int words) => new(1, [.. Enumerable.Repeat(new InterlinearWord("x", "x", "seven letters", "x", ""), words)], []);

        Assert.Equal(2, Of(1).Lines);
        Assert.True(Of(10).Lines > 2);
        Assert.True(Of(40).Lines > Of(10).Lines);
    }
}
