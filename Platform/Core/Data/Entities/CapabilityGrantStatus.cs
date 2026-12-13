namespace GenHTTP.Lambda.Data.Entities;

/// <summary>
/// What was decided about a capability for one lambda: whether its owner
/// asked for it, and whether the operator allowed it.
/// </summary>
/// <remarks>
/// The decision alone: whether the lambda may use the capability is this and
/// the rule of its tier together (see <c>CapabilityAccess</c>), since a
/// decision about the lambda comes before what its tier allows. Stored as its
/// number, as the tier is, and named by
/// <see cref="CapabilityGrantStatusNames"/>; a number no member has reads as
/// nothing asked or decided.
/// </remarks>
public enum CapabilityGrantStatus
{

    /// <summary>
    /// The owner asked, and the operator has not decided yet.
    /// </summary>
    Requested = 0,

    /// <summary>
    /// The operator allowed it - asked for or not.
    /// </summary>
    Allowed = 1,

    /// <summary>
    /// The operator turned the request down, or took back what they had
    /// allowed. The owner may ask again.
    /// </summary>
    Declined = 2

}
