using Dapper;
using Pgvector;

namespace CodeSemanticIndexer.Persistence;

/// <summary>
/// Lets Dapper pass a <see cref="Vector"/> as a query parameter. Dapper inspects parameter types
/// up front to pick a <c>DbType</c> and has no built-in mapping for pgvector's CLR type (even
/// though Npgsql itself resolves it fine once <c>NpgsqlDataSourceBuilder.UseVector()</c> has run) -
/// registering this handler is what lets <see cref="CodeDocumentRepository"/> pass a
/// <see cref="Vector"/> straight through as an anonymous-object parameter.
/// </summary>
public sealed class VectorTypeHandler : SqlMapper.TypeHandler<Vector>
{
    public static void Register() => SqlMapper.AddTypeHandler(new VectorTypeHandler());

    public override void SetValue(System.Data.IDbDataParameter parameter, Vector? value)
    {
        parameter.Value = value;
    }

    public override Vector Parse(object value) => (Vector)value;
}
