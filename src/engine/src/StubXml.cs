using System.Net;
using System.Xml;

namespace Proofmark;

/// <summary>
/// XML 글 안에 적힌 다른 파일(DTD, 엔터티, 스키마, XSLT가 넣는 것)을 .NET이 스스로 열 때 쓰는 객체를 대신한다(#317). 그 경로는 부르는 자리에 없다. 여는 파일을 본 것으로 적고, 보낸 것이면 그 자리를 연다
/// (<see cref="StubShadow.Opening"/>). 주소는 늘 사용자가 적은 경로로 푼다: 파일 하나만 보냈으면 그 옆의 파일은 보낸 자리에 없고, 사용자가 만든 객체는 보낸 자리를 모른다.
/// </summary>
/// <param name="inner">일을 맡길 객체. 없으면 사용자가 막 만든 <see cref="XmlUrlResolver"/>를 대신하는 것이다.</param>
internal sealed class StubXml(XmlResolver? inner) : XmlUrlResolver
{
    static readonly StubXml Files = new(XmlResolver.FileSystemResolver);

    /// <summary>.NET의 메서드가 파일을 여는가. 사용자가 재정의한 것은 그 안에서 여는 자리를 감쌌다.</summary>
    readonly bool opens = inner is null || Opens(inner.GetEntity), opensLater = inner is null || Opens(inner.GetEntityAsync);

    public override ICredentials? Credentials
    {
        set
        {
            if (inner is null) base.Credentials = value;
            else inner.Credentials = value!;
        }
    }

    /// <summary>.NET에 넘길 객체를 바꾼다. 늘 던지는 것은 여는 것이 없다.</summary>
    public static XmlResolver Of(XmlResolver resolver) => resolver is StubXml || resolver == ThrowingResolver ? resolver : resolver == FileSystemResolver ? Files : new StubXml(resolver);

    public override Uri ResolveUri(Uri? baseUri, string? relativeUri)
    {
        var (from, to) = (Shown(baseUri), relativeUri is null ? null : StubShadow.Full(relativeUri));
        return inner is null ? base.ResolveUri(from, to) : inner.ResolveUri(from, to);
    }

    public override bool SupportsType(Uri absoluteUri, Type? type) => inner is null ? base.SupportsType(absoluteUri, type) : inner.SupportsType(absoluteUri, type);

    public override object? GetEntity(Uri absoluteUri, string? role, Type? ofObjectToReturn)
    {
        var from = opens ? Sent(absoluteUri) : absoluteUri;
        try
        {
            return inner is null ? base.GetEntity(from, role, ofObjectToReturn) : inner.GetEntity(from, role, ofObjectToReturn);
        }
        catch (Exception error) when (StubShadow.Show(error))
        {
            throw;
        }
    }

    public override async Task<object> GetEntityAsync(Uri absoluteUri, string? role, Type? ofObjectToReturn)
    {
        var from = opensLater ? Sent(absoluteUri) : absoluteUri;
        try
        {
            return await (inner is null ? base.GetEntityAsync(from, role, ofObjectToReturn) : inner.GetEntityAsync(from, role, ofObjectToReturn)).ConfigureAwait(false);
        }
        catch (Exception error) when (StubShadow.Show(error))
        {
            throw;
        }
    }

    static bool Opens(Delegate work) => work.Method.DeclaringType == typeof(XmlUrlResolver) || work.Target == FileSystemResolver;

    /// <summary>여는 파일을 적고, 열 자리의 주소를 준다.</summary>
    static Uri Sent(Uri address) => address is { IsAbsoluteUri: true, IsFile: true } && StubShadow.Opening(StubShadow.Full(address.LocalPath)) is var to && to != address.LocalPath ? new(to) : address;

    /// <summary>보낸 자리의 주소면 사용자가 적은 경로의 것으로.</summary>
    static Uri? Shown(Uri? address) => address is { IsAbsoluteUri: true, IsFile: true } && StubShadow.Full(address.LocalPath) is var path && path != address.LocalPath ? new(path) : address;
}
