namespace CCIScovery.Web.Models.ViewModels;

public sealed record AdminDashboardViewModel(
    int Organizations,
    int PendingOrganizations,
    int PendingEvents,
    int ApprovedEvents,
    int Users
);
