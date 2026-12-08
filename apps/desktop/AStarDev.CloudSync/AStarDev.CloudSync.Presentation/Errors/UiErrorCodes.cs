using AStarDev.CloudSync.Errors;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Presentation.Errors;

internal static class UiErrorCodes
{
    public static readonly ErrorCode MalformedResource = For("CS-UI-0001");
    public static readonly ErrorCode DuplicateKey = For("CS-UI-0002");
    public static readonly ErrorCode ForeignKey = For("CS-UI-0003");
    public static readonly ErrorCode ScreenNotRegistered = For("CS-UI-0004");
    public static readonly ErrorCode NotifierUnavailable = For("CS-UI-0005");
    public static readonly ErrorCode NotifierFailed = For("CS-UI-0006");
    public static readonly ErrorCode NoApplication = For("CS-UI-0007");
    public static readonly ErrorCode UnknownTheme = For("CS-UI-0008");
    public static readonly ErrorCode LocalisationResourcesInvalid = For("CS-UI-0009");
    public static readonly ErrorCode NotifierDidNotStart = For("CS-UI-0010");

    private static ErrorCode For(string value) => ErrorCode.Create(value) is Ok<ErrorCode, InvalidErrorCode> ok ? ok.Value : default;
}
