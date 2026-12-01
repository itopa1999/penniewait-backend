using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PennieWait.Infrastructure.Payment.Flutterwave;
using PennieWait.Infrastructure.Payment.Monnify;
using PennieWait.Infrastructure.Payment.Paystack;
namespace PennieWait.Infrastructure.Payment;

public static class DependencyInjection
{
    public static IServiceCollection AddPaymentServices(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        // Bind Paystack Settings
        services.Configure<PaystackSettings>(
            configuration.GetSection(PaystackSettings.SectionName));

        services.Configure<FlutterwaveSettings>(
            configuration.GetSection(FlutterwaveSettings.SectionName));

        services.Configure<MonnifySettings>(
            configuration.GetSection(MonnifySettings.SectionName));

        return services;
    }

}