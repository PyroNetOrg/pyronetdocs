using System.Text;
using PyroNet.TL.Schema;

namespace PyroNetDocs;

internal sealed class RichTextBuilder
{
    private readonly StringBuilder _sb = new();
    private readonly List<IMessageEntity> _entities = [];

    public RichTextBuilder Text(string value)
    {
        _sb.Append(value);
        return this;
    }

    public RichTextBuilder Bold(string value)
    {
        var offset = _sb.Length;
        _sb.Append(value);
        _entities.Add(new MessageEntityBold { Offset = offset, Length = value.Length });
        return this;
    }

    public RichTextBuilder Code(string value)
    {
        var offset = _sb.Length;
        _sb.Append(value);
        _entities.Add(new MessageEntityCode { Offset = offset, Length = value.Length });
        return this;
    }

    public RichTextBuilder Pre(string code, string language = "csharp")
    {
        var offset = _sb.Length;
        _sb.Append(code);
        _entities.Add(new MessageEntityPre { Offset = offset, Length = code.Length, Language = language });
        return this;
    }

    public (string Message, List<IMessageEntity> Entities) Build()
        => (_sb.ToString(), _entities);
}
