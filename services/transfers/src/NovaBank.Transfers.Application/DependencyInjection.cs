using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using NovaBank.Transfers.Application.Transfers;

namespace NovaBank.Transfers.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddValidatorsFromAssemblyContaining<RequestTransferValidator>(includeInternalTypes: true);
        services.AddScoped<RequestTransferHandler>();
        services.AddScoped<GetTransferHandler>();
        services.AddScoped<ApplyTransferOutcomeHandler>();
        services.AddSingleton(TimeProvider.System);
        return services;
    }
}
