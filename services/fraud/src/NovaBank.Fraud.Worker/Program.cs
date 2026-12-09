using NovaBank.Fraud.Worker;

// Worker Service: um host .NET sem servidor HTTP. Só BackgroundServices (aqui, o consumidor Kafka).
var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddFraudWorker(builder.Configuration);

var host = builder.Build();
await host.RunAsync();
