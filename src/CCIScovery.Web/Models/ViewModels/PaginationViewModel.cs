namespace CCIScovery.Web.Models.ViewModels;

public sealed record PaginationViewModel(
    int Page,
    int TotalPages,
    string AriaLabel,
    string Action,
    string Controller,
    IDictionary<string, string?>? RouteValues = null
);
