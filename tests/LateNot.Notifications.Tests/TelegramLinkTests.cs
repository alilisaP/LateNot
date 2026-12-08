using LateNot.Notifications.Domain;
using NodaTime;

namespace LateNot.Notifications.Tests;

public class TelegramLinkTests
{
    private static readonly Instant Now = Instant.FromUtc(2026, 11, 25, 12, 0);

    [Fact]
    public void Correct_code_links_the_chat()
    {
        var link = new TelegramLink("K7M2QX9D", Now);

        var ok = link.TryComplete("K7M2QX9D", chatId: 42, Now + Duration.FromMinutes(1));

        Assert.True(ok);
        Assert.True(link.IsLinked);
        Assert.True(link.IsAuthorized(42));
    }

    [Fact]
    public void Code_is_case_and_whitespace_insensitive()
    {
        var link = new TelegramLink("K7M2QX9D", Now);

        Assert.True(link.TryComplete("  k7m2qx9d ", 42, Now));
    }

    [Fact]
    public void Wrong_code_does_not_link_and_keeps_the_pending_code()
    {
        var link = new TelegramLink("K7M2QX9D", Now);

        Assert.False(link.TryComplete("AAAAAAAA", 666, Now));
        Assert.False(link.IsLinked);
        Assert.False(link.IsAuthorized(666));
        Assert.True(link.TryComplete("K7M2QX9D", 42, Now)); // the real owner can still finish
    }

    [Fact]
    public void Expired_code_is_rejected()
    {
        var link = new TelegramLink("K7M2QX9D", Now);

        Assert.False(link.TryComplete("K7M2QX9D", 42, Now + TelegramLink.CodeLifetime + Duration.FromSeconds(1)));
        Assert.False(link.IsLinked);
    }

    [Fact]
    public void Code_works_only_once()
    {
        var link = new TelegramLink("K7M2QX9D", Now);
        link.TryComplete("K7M2QX9D", 42, Now);

        Assert.False(link.TryComplete("K7M2QX9D", 99, Now));
        Assert.True(link.IsAuthorized(42));
        Assert.False(link.IsAuthorized(99));
    }

    [Fact]
    public void Unlinked_link_authorizes_nobody()
    {
        var link = new TelegramLink("K7M2QX9D", Now);

        Assert.False(link.IsAuthorized(42));
    }

    [Fact]
    public void Issuing_a_new_code_invalidates_the_old_one_but_keeps_the_linked_chat()
    {
        var link = new TelegramLink("OLDCODE1", Now);
        link.TryComplete("OLDCODE1", 42, Now);

        link.IssueCode("NEWCODE2", Now);

        Assert.True(link.IsAuthorized(42));                     // still linked until the new chat proves itself
        Assert.False(link.TryComplete("OLDCODE1", 7, Now));
        Assert.True(link.TryComplete("NEWCODE2", 7, Now));
        Assert.True(link.IsAuthorized(7));
        Assert.False(link.IsAuthorized(42));
    }

    [Fact]
    public void Generated_codes_are_8_unambiguous_characters_and_differ()
    {
        var codes = Enumerable.Range(0, 50).Select(_ => TelegramLink.NewCode()).ToList();

        Assert.All(codes, c =>
        {
            Assert.Equal(8, c.Length);
            Assert.DoesNotContain(c, ch => "01OIL".Contains(ch));
        });
        Assert.True(codes.Distinct().Count() > 45);
    }

    [Fact]
    public void Blank_code_is_rejected_when_issuing()
        => Assert.Throws<ArgumentException>(() => new TelegramLink(" ", Now));

    [Fact]
    public void Unlinking_forgets_the_chat_and_any_pending_code_and_stops_authorising_it()
    {
        var now = Instant.FromUtc(2026, 12, 8, 12, 0);
        var link = new TelegramLink("K7M2QX9D", now);
        Assert.True(link.TryComplete("K7M2QX9D", 4242, now));
        link.IssueCode("ZZZZZZZZ", now); // a new code while linked, e.g. to move to another chat

        link.Unlink();

        Assert.False(link.IsLinked);
        Assert.Null(link.ChatId);
        Assert.Null(link.LinkedAt);
        Assert.Null(link.PendingCode);
        Assert.False(link.IsAuthorized(4242));
        Assert.False(link.TryComplete("ZZZZZZZZ", 4242, now)); // the old code no longer works
    }

    [Fact]
    public void A_chat_can_be_linked_again_after_unlinking()
    {
        var now = Instant.FromUtc(2026, 12, 8, 12, 0);
        var link = new TelegramLink("AAAAAAAA", now);
        link.TryComplete("AAAAAAAA", 1, now);
        link.Unlink();

        link.IssueCode("BBBBBBBB", now);

        Assert.True(link.TryComplete("BBBBBBBB", 2, now));
        Assert.True(link.IsAuthorized(2));
        Assert.False(link.IsAuthorized(1));
    }
}
