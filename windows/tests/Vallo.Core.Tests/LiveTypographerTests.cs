using Vallo.Core;
using Xunit;

namespace Vallo.Core.Tests;

public class LiveTypographerTests
{
    static readonly LiveOptions All = new(Typography: true, Emoji: EmojiBrackets.Millennial);

    static List<TypoEdit?> TypeAll(LiveTypographer live, string text) =>
        TextElements.Split(text).Select(c => live.Typed(c, Language.Ru, All)).ToList();

    [Theory]
    [InlineData(" ", Language.Ru, "«")]
    [InlineData("о", Language.Ru, "»")]
    [InlineData("\n", Language.Ru, "«")]
    [InlineData(" ", Language.En, "“")]
    [InlineData("d", Language.En, "”")]
    [InlineData("о", Language.En, "»")]
    [InlineData("d", Language.Ru, "”")]
    public void QuoteAfterMovingCaretUsesTextOnTheLeft(string left, Language hint, string expected)
    {
        var live = new LiveTypographer();
        Assert.True(live.NeedsLeftChar);
        live.SeedLeft(left);
        Assert.Equal(new TypoEdit(0, expected), live.Typed("\"", hint, All));
        Assert.False(live.NeedsLeftChar);
    }

    [Fact]
    public void ApostropheAfterMovingCaretUsesTextOnBothSides()
    {
        var live = new LiveTypographer();
        live.SeedLeft("n");
        Assert.Null(live.Typed("'", Language.En, All));
        Assert.Equal(new TypoEdit(1, "’t"), live.Typed("t", Language.En, All));
        Assert.Equal(new TypoEdit(2, "'t"), live.Backspace());
    }

    [Fact]
    public void MiddleDotOnSpaceAndUndo()
    {
        var live = new LiveTypographer();
        var edits = TypeAll(live, "Москва .. ");
        Assert.All(edits.SkipLast(1), edit => Assert.Null(edit));
        Assert.Equal(new TypoEdit(2, "· "), edits[^1]);
        Assert.Equal(new TypoEdit(2, ".. "), live.Backspace());
        Assert.Null(live.Typed("а", Language.Ru, All));
    }

    [Fact]
    public void RubleAfterLayoutFix()
    {
        // «850he,» + пробел: свитчер заменил «he, » на «руб » — типографика должна увидеть рубли
        var live = new LiveTypographer();
        live.Reset(knownLineStart: true);
        TypeAll(live, "850he,");
        Assert.Equal(new TypoEdit(4, "\u00A0₽ "), live.Replaced(3, "руб ", Language.Ru, All));
        Assert.Equal(new TypoEdit(3, "руб "), live.Backspace());
    }

    [Fact]
    public void ReplacedWithoutWholeWordInMemoryDoesNothing()
    {
        // слово в памяти не целиком (клик посреди) — не знаем, что на экране, молчим
        var live = new LiveTypographer();
        live.Reset();
        TypeAll(live, "he,");
        Assert.Null(live.Replaced(5, "привет ", Language.Ru, All));
    }

    [Fact]
    public void EmojiUndoCountsWhatPersonSees()
    {
        var live = new LiveTypographer();
        live.Reset(knownLineStart: true);
        var edits = TypeAll(live, "ок)) ");
        Assert.Equal(new TypoEdit(2, "😄 "), edits[^1]);
        // смайлик — один символ: Backspace стирает 2 (смайлик и пробел) и возвращает скобки
        Assert.Equal(new TypoEdit(2, ")) "), live.Backspace());
    }

    [Fact]
    public void DashOnSpaceAndUndo()
    {
        var live = new LiveTypographer();
        live.Reset(knownLineStart: true);
        Assert.Equal(new TypoEdit(2, " — "), TypeAll(live, "раз - ")[^1]);
        Assert.Equal(new TypoEdit(3, " - "), live.Backspace());
        // отменённое больше не трогаем
        Assert.Null(live.Typed("д", Language.Ru, All));
    }

    [Fact]
    public void BackspaceWithoutEditIsPlain()
    {
        var live = new LiveTypographer();
        live.Reset(knownLineStart: true);
        TypeAll(live, "привет");
        Assert.Null(live.Backspace());
    }

    [Fact]
    public void TypographyOffKeepsDashButEmojiWorks()
    {
        var live = new LiveTypographer();
        live.Reset(knownLineStart: true);
        var opts = new LiveOptions(Typography: false, Emoji: EmojiBrackets.Zoomer);
        Assert.All(TextElements.Split("раз - "), c => Assert.Null(live.Typed(c, Language.Ru, opts)));
        live.Reset(knownLineStart: true);
        // ToList: Select(...).Last() над списком в .NET зовёт функцию только для последнего элемента
        var last = TextElements.Split("ору))) ").Select(c => live.Typed(c, Language.Ru, opts)).ToList()[^1];
        Assert.Equal(new TypoEdit(3, "💀 "), last);
    }
}
