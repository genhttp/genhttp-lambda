using GenHTTP.Api.Content.Documentation;

using GenHTTP.Lambda.Services.Meta.Model;

namespace GenHTTP.Lambda.Rest.Model;

[Summary("What the panel's list marks of a lambda's capabilities, beside the data it keeps (`uses`).")]
public sealed record AdminCapabilityMarks(
    [Summary("The ids of the capabilities keeping no data it may use - `connectivity`, say - by its tier's rule or the operator's decision")]
    List<string> Granted,
    [Summary("The ids of those it asked for and waits for")]
    List<string> Requested
)
{

    public static AdminCapabilityMarks Of(LambdaCapabilityMarks marks) => new([.. marks.Granted], [.. marks.Requested]);

}
