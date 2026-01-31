namespace MicroORM_Using_ADO
{
    public interface IMicroORM
    {
        Task<List<T>> ExecuteQueryAsync<T>(string Query, bool isStoredProcedure, IEnumerable<DynamicParameters>? parameters = null, int? commandTimeoutSeconds = null, bool sequentialAccess = true, CancellationToken cancellationToken = default) where T : new();

        Task<int> ExecuteNonQueryAsync(string Query, bool isStoredProcedure, IEnumerable<DynamicParameters>? parameters = null, int? commandTimeoutSeconds = null, CancellationToken cancellationToken = default);

        Task<TOut> ExecuteNonQueryAsync<TOut>(string Query, bool isStoredProcedure, IEnumerable<DynamicParameters>? parameters = null, int? commandTimeoutSeconds = null, CancellationToken cancellationToken = default) where TOut : new();

        Task<T?> ExecuteScalarAsync<T>(string Query, bool isStoredProcedure, IEnumerable<DynamicParameters>? parameters = null, int? commandTimeoutSeconds = null, CancellationToken cancellationToken = default);
        Task<string> ExecuteQueryMultipleAsJsonAsync(string query, bool isStoredProcedure, IReadOnlyList<string>? resultSetNames = null, IEnumerable<DynamicParameters>? parameters = null, int? commandTimeoutSeconds = null, CancellationToken cancellationToken = default);
    }
}
