using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using tm_graph_src.Options;

namespace tm_graph_src.Extensions;

public static class DatabaseServiceCollectionExtensions
{
    public static IServiceCollection AddAppDatabase(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<DbOptions>()
            .Bind(configuration.GetSection(DbOptions.SectionName))
            .ValidateOnStart();

        services.AddDbContext<AppDbContext>((sp, options) =>
        {
            var dbConfig = sp.GetRequiredService<IOptions<DbOptions>>();
            options.UseNpgsql(dbConfig.Value.ConnectionString);
        });

        return services;
    }
}
