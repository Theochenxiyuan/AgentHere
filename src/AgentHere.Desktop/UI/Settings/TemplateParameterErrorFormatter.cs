using AgentHere.Core.Execution;
using AgentHere.Desktop.Localization;

namespace AgentHere.Desktop.UI.Settings;

internal static class TemplateParameterErrorFormatter
{
    internal static string Format(TemplateParameterValidationError error) =>
        error.Kind switch
        {
            TemplateParameterErrorKind.ReservedName =>
                Loc.Format("Str_Settings_Templates_Err_ParamReservedName", error.Name ?? error.Token),
            TemplateParameterErrorKind.EmptyOption =>
                Loc.Format("Str_Settings_Templates_Err_ParamEmptyOption", error.Name ?? error.Token),
            TemplateParameterErrorKind.DuplicateOption =>
                Loc.Format("Str_Settings_Templates_Err_ParamDuplicateOption", error.Name ?? error.Token),
            TemplateParameterErrorKind.ConflictingDefinition =>
                Loc.Format("Str_Settings_Templates_Err_ParamConflict", error.Name ?? error.Token),
            _ =>
                Loc.Format("Str_Settings_Templates_Err_ParamInvalidName", error.Token),
        };
}
