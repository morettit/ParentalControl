using ParentalControl.Tracking;

namespace ParentalControl.Tests;

public sealed class DnsMessageTests
{
    [Fact]
    public void BuildBlockedDnsResponse_DropsEdnsRecordAndAppendsAnswerAfterQuestion()
    {
        var query = TestDns.BuildQuery(0x1234, "blocked.example", TestDns.TypeA, withEdns: true);

        var response = DnsMessage.BuildBlockedDnsResponse(query);

        var questionEnd = TestDns.QuestionEnd(query);
        Assert.Equal(questionEnd + 16, response.Length);
        Assert.Equal(1, TestDns.ReadUInt16(response, 4));
        Assert.Equal(1, TestDns.ReadUInt16(response, 6));
        Assert.Equal(0, TestDns.ReadUInt16(response, 10));
        Assert.Equal(TestDns.TypeA, TestDns.ReadUInt16(response, questionEnd + 2));
        Assert.Equal(4, TestDns.ReadUInt16(response, questionEnd + 10));
        Assert.All(response[^4..], value => Assert.Equal(0, value));
        Assert.True(DnsMessage.IsValidDnsResponse(query, response));
    }

    [Fact]
    public void BuildBlockedDnsResponse_AnswersAaaaWithUnspecifiedIpv6Address()
    {
        var query = TestDns.BuildQuery(0x2222, "blocked.example", TestDns.TypeAaaa);

        var response = DnsMessage.BuildBlockedDnsResponse(query);

        var questionEnd = TestDns.QuestionEnd(query);
        Assert.Equal(TestDns.TypeAaaa, TestDns.ReadUInt16(response, questionEnd + 2));
        Assert.Equal(16, TestDns.ReadUInt16(response, questionEnd + 10));
        Assert.Equal(questionEnd + 12 + 16, response.Length);
    }

    [Fact]
    public void BuildBlockedDnsResponse_ReturnsEmptyNoErrorAnswerForOtherRecordTypes()
    {
        var query = TestDns.BuildQuery(0x3333, "blocked.example", TestDns.TypeHttps);

        var response = DnsMessage.BuildBlockedDnsResponse(query);

        Assert.Equal(0, TestDns.ResponseCode(response));
        Assert.Equal(0, TestDns.ReadUInt16(response, 6));
        Assert.Equal(TestDns.QuestionEnd(query), response.Length);
    }

    [Fact]
    public void ResponseHeaders_KeepRecursionDesiredAndSetResponseFlags()
    {
        var query = TestDns.BuildQuery(0x4444, "blocked.example");

        var blocked = DnsMessage.BuildBlockedDnsResponse(query);
        var failure = DnsMessage.BuildFailureDnsResponse(query);
        var nameError = DnsMessage.BuildNameErrorDnsResponse(query);

        Assert.Equal(0x81, blocked[2]);
        Assert.Equal(0x80, blocked[3]);
        Assert.Equal(0x81, failure[2]);
        Assert.Equal(2, TestDns.ResponseCode(failure));
        Assert.Equal(1, TestDns.ReadUInt16(failure, 4));
        Assert.Equal(TestDns.QuestionEnd(query), failure.Length);
        Assert.Equal(0x81, nameError[2]);
        Assert.Equal(3, TestDns.ResponseCode(nameError));
        Assert.Equal(0, TestDns.ReadUInt16(nameError, 6));
        Assert.Equal(TestDns.QuestionEnd(query), nameError.Length);
    }

    [Fact]
    public void TryReadQuestion_ReadsNameTypeAndRejectsResponsesOrMultipleQuestions()
    {
        var query = TestDns.BuildQuery(0x5555, "WWW.Example.COM", TestDns.TypeAaaa);

        Assert.True(DnsMessage.TryReadQuestion(query, out var question));
        Assert.Equal("www.example.com", question.Name);
        Assert.Equal(TestDns.TypeAaaa, question.Type);

        var response = (byte[])query.Clone();
        response[2] |= 0x80;
        Assert.False(DnsMessage.TryReadQuestion(response, out _));

        var twoQuestions = (byte[])query.Clone();
        twoQuestions[5] = 2;
        Assert.False(DnsMessage.TryReadQuestion(twoQuestions, out _));
    }

    [Fact]
    public void TryReadQuestion_ReplacesControlCharactersAndDotsInsideLabels()
    {
        var query = TestDns.BuildQuery(0x6666, "abcd.example.com");
        query[13] = (byte)'\n';
        query[14] = (byte)'.';

        Assert.True(DnsMessage.TryReadQuestion(query, out var question));
        Assert.Equal("??cd.example.com", question.Name);
    }

    [Fact]
    public void TryReadDnsName_ReturnsNullForRootQuery()
    {
        var root = TestDns.BuildQuery(0x7777, "");

        Assert.True(DnsMessage.TryReadQuestion(root, out var question));
        Assert.Equal("", question.Name);
        Assert.Null(DnsMessage.TryReadDnsName(root));
    }

    [Fact]
    public void IsValidDnsResponse_RequiresTheResponseFlag()
    {
        var query = TestDns.BuildQuery(0x8888, "example.com");

        Assert.False(DnsMessage.IsValidDnsResponse(query, query));
        Assert.True(DnsMessage.IsValidDnsResponse(
            query,
            TestDns.BuildUpstreamAnswer(query)));
    }
}
