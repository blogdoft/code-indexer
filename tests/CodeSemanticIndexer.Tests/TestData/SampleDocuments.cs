namespace CodeSemanticIndexer.Tests.TestData;

/// <summary>Minimal, spec-shaped JSON lines reused across reader/indexer tests.</summary>
public static class SampleDocuments
{
    public const string TypeDocument =
        """
        {"namespace":"MyApp.Services","name":"OrderService","fullName":"MyApp.Services.OrderService","typeKind":"class","id":"T:MyApp.Services.OrderService","kind":"type","language":"csharp","project":"MyApp.Services","sourceHash":"abc123","analyzedAt":"2026-08-24T10:30:00.0000000+00:00","source":{"file":"src/OrderService.cs","startLine":1,"endLine":10},"embeddingText":"Entity kind: type.\n\nType: MyApp.Services.OrderService"}
        """;

    public const string MethodDocument =
        """
        {"namespace":"MyApp.Services","type":"MyApp.Services.OrderService","member":"CreateAsync","signature":"Task<OrderDto> CreateAsync(CreateOrderRequest request)","id":"M:MyApp.Services.OrderService.CreateAsync(MyApp.Dto.CreateOrderRequest)","kind":"method","language":"csharp","project":"MyApp.Services","sourceHash":"abc123","analyzedAt":"2026-08-24T10:30:00.0000000+00:00","calls":[{"target":"M:MyApp.Domain.IOrderRepository.SaveAsync(MyApp.Domain.Order)","order":0,"scope":"internal"}],"source":{"file":"src/OrderService.cs","startLine":20,"endLine":30},"embeddingText":"Entity kind: method.\n\nMethod: CreateAsync"}
        """;

    public const string MethodDocumentEmptyEmbeddingText =
        """
        {"namespace":"MyApp.Services","type":"MyApp.Services.OrderService","member":"Dispose","signature":"void Dispose()","id":"M:MyApp.Services.OrderService.Dispose()","kind":"method","project":"MyApp.Services","embeddingText":""}
        """;

    public const string MethodDocumentMissingEmbeddingText =
        """
        {"namespace":"MyApp.Services","type":"MyApp.Services.OrderService","member":"Dispose","signature":"void Dispose()","id":"M:MyApp.Services.OrderService.Dispose()","kind":"method","project":"MyApp.Services"}
        """;
}
