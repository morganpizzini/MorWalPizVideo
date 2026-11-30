
var builder = DistributedApplication.CreateBuilder(args);

var frontendGroup = builder.AddGroup("Frontend");
var backendGroup = builder.AddGroup("Backend");
var serviceGroup = builder.AddGroup("Services");
var shopGroup = builder.AddGroup("Shop");

var frontoffice = builder.AddProject<Projects.MorWalPizVideo_ServerAPI>("server")
    .InGroup(frontendGroup);

builder.AddJavaScriptApp("morwalpizvideo", "../frontend", "dev:morwalpizvideo-client")
    .WithReference(frontoffice)
    .WaitFor(frontoffice)
    .WithEnvironment("ASPNETCORE_URLS", frontoffice.GetEndpoint("https"))
    .WithEnvironment("BROWSER", "none")
    .WithHttpEndpoint(port: 5174, env: "PORT")
    .InGroup(frontendGroup);

// The local Workshop browser origin is http://localhost:5179; production uses only
// https://workshop.morwalpiz.com in the ServerAPI credentialed CORS policy.
builder.AddJavaScriptApp("shooter-workshop", "../frontend", "dev:shooter-workshop-client")
    .WithReference(frontoffice)
    .WaitFor(frontoffice)
    .WithEnvironment("ASPNETCORE_URLS", frontoffice.GetEndpoint("https"))
    .WithEnvironment("BROWSER", "none")
    .WithHttpEndpoint(port: 5179, env: "PORT")
    .InGroup(frontendGroup);

builder.AddJavaScriptApp("shooter-booking", "../frontend", "dev:shooter-booking-client")
    .WithReference(frontoffice)
    .WaitFor(frontoffice)
    .WithEnvironment("ASPNETCORE_URLS", frontoffice.GetEndpoint("https"))
    .WithEnvironment("BROWSER", "none")
    .WithHttpEndpoint(port: 5181, env: "PORT")
    .InGroup(frontendGroup);

builder.AddJavaScriptApp("ask", "../frontend", "dev:ask-client")
    .WithReference(frontoffice)
    .WaitFor(frontoffice)
    .WithEnvironment("ASPNETCORE_URLS", frontoffice.GetEndpoint("https"))
    .WithEnvironment("BROWSER", "none")
    .WithHttpEndpoint(port: 5176, env: "PORT")
    .InGroup(frontendGroup);

builder.AddJavaScriptApp("morwalpizshop", "../frontend", "dev:morwalpiz-shop-client")
    .WithReference(frontoffice)
    .WaitFor(frontoffice)
    .WithEnvironment("ASPNETCORE_URLS", frontoffice.GetEndpoint("https"))
    .WithEnvironment("BROWSER", "none")
    .WithHttpEndpoint(port: 5175, env: "PORT")
    .InGroup(shopGroup);

var backoffice = builder.AddProject<Projects.MorWalPizVideo_BackOffice>("backoffice")
                    .InGroup(backendGroup);

var shootingRange = builder.AddProject<Projects.MorWalPizVideo_ShootingRange>("shooting-range")
    .InGroup(backendGroup);

var freezerAnalysis = builder.AddProject<Projects.FreezerAnalysis_Api>("freezer-analysis-api")
    .InGroup(backendGroup);

builder.AddJavaScriptApp("freezer-analysis", "../frontend", "dev:freezer-analysis")
    .WithReference(freezerAnalysis)
    .WaitFor(freezerAnalysis)
    .WithEnvironment("VITE_FREEZER_API_BASE_URL", "")
    .WithEnvironment("VITE_FREEZER_API_PROXY_TARGET", freezerAnalysis.GetEndpoint("https"))
    .WithEnvironment("BROWSER", "none")
    .WithHttpEndpoint(port: 5178, env: "PORT")
    .InGroup(frontendGroup);

builder.AddJavaScriptApp("shooting-range-client", "../frontend", "dev:shooting-range-client")
    .WithReference(shootingRange)
    .WaitFor(shootingRange)
    .WithEnvironment("ASPNETCORE_URLS", shootingRange.GetEndpoint("https"))
    .WithEnvironment("BROWSER", "none")
    .WithEnvironment("SHOOTING_RANGE", "development")
    .WithEnvironment("VITE_SHOOTING_RANGE", "development")
    .WithHttpEndpoint(port: 5177, env: "PORT")
    .InGroup(frontendGroup);

builder.AddJavaScriptApp("back-office-spa", "../frontend", "dev:back-office-spa")
    .WithReference(backoffice)
    .WaitFor(backoffice)
    .WithEnvironment("ASPNETCORE_URLS", backoffice.GetEndpoint("https"))
    .WithEnvironment("BROWSER", "none")
    .WithHttpEndpoint(port: 5173,env: "PORT")
    .InGroup(backendGroup);

builder.AddProject<Projects.MorWalPizVideo_ShortLinks>("morwalpizvideo-shortlinks")
    .InGroup(serviceGroup);

builder.Build().Run();

static class AspireHostingExtensions
{
    public static IResourceBuilder<Resource> AddGroup(this IDistributedApplicationBuilder builder, string name) =>
        builder.AddResource(new GroupResource(name))
            .WithInitialState(new()
            {
                State = new(KnownResourceStates.Running, KnownResourceStateStyles.Success),
                ResourceType = "Group",
                Properties = []
            });

    public static IResourceBuilder<T> InGroup<T>(this IResourceBuilder<T> builder, IResourceBuilder<IResource> group)
        where T : IResource
    {
        if (builder.Resource.TryGetAnnotationsOfType<ResourceSnapshotAnnotation>(out var annot))
        {
            foreach (var snapshot in annot)
            {
                snapshot.InitialSnapshot.GetType().GetProperty("Properties")?.SetValue(snapshot.InitialSnapshot,
                    snapshot.InitialSnapshot.Properties.Add(new("resource.parentName", "data")));
            }
        }
        else
        {
            builder.WithInitialState(new()
            {
                ResourceType = builder.Resource.GetType().Name ?? "Unknown",
                Properties =
                [
                    new("resource.parentName", group.Resource.Name),
                ]
            });
        }

        return builder;
    }


    class GroupResource(string name) : Resource(name)
    {
    }
}