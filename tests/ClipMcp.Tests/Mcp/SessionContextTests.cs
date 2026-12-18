using ClipMcp.Mcp;

namespace ClipMcp.Tests.Mcp;

public sealed class SessionContextTests
{
    [Fact]
    public void Uses_session_id_from_claude_code_when_available()
    {
        var context = new SessionContext(" abc-123 ", "/work");

        Assert.Equal("abc-123", context.SessionId);
        Assert.Equal("/work", context.WorkingDirectory);
    }

    [Fact]
    public void Generates_a_session_id_per_process_otherwise()
    {
        var first = new SessionContext(null, "/work");
        var second = new SessionContext("", "/work");

        Assert.Equal(32, first.SessionId.Length);
        Assert.NotEqual(first.SessionId, second.SessionId);
    }
}
