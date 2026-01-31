using Microsoft.Data.SqlClient;
using System.Collections.Concurrent;
using System.ComponentModel.DataAnnotations.Schema;
using System.Data;
using System.Globalization;
using System.Linq.Expressions;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;

namespace MicroORM_Using_ADO
{
    public sealed class MicroORM : IMicroORM
    {
        private readonly string _connectionString;
        private readonly ILogger<MicroORM> _logger;
        private const int DefaultCommandTimeoutSeconds = 30;
        private static readonly ConcurrentDictionary<Type, PropertyInfo[]> _typePropertiesCache = new();
        private static readonly ConcurrentDictionary<string, object> _mapperCache = new();
        private static readonly ConcurrentDictionary<Type, Dictionary<string, Action<object, object?>>> _outputSetterCache = new();

        public MicroORM(string connectionString, ILogger<MicroORM> logger)
        {
            _connectionString = !string.IsNullOrWhiteSpace(connectionString)
                ? connectionString
                : throw new ArgumentException("Connection string cannot be null or whitespace.", nameof(connectionString));

            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }
        public async Task<List<T>> ExecuteQueryAsync<T>(string Query, bool isStoredProcedure, IEnumerable<DynamicParameters>? parameters = null, int? commandTimeoutSeconds = 30, bool sequentialAccess = true, CancellationToken cancellationToken = default) where T : new()
        {
            if (string.IsNullOrWhiteSpace(Query))
                throw new ArgumentException("Command text / stored procedure name cannot be null or empty.", nameof(Query));
            var sw = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                await using var connection = new SqlConnection(_connectionString);
                await using var command = CreateCommand(connection, Query, isStoredProcedure, parameters, commandTimeoutSeconds);
                await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
                var behavior = CommandBehavior.CloseConnection;
                if (sequentialAccess) behavior |= CommandBehavior.SequentialAccess;
                await using var reader = await command.ExecuteReaderAsync(behavior, cancellationToken).ConfigureAwait(false);
                var sqlReader = (SqlDataReader)reader;
                var mapper = GetOrCreateMapper<T>(sqlReader);
                var result = new List<T>();
                while (await sqlReader.ReadAsync(cancellationToken).ConfigureAwait(false))
                {
                    result.Add(mapper(sqlReader));
                }
                _logger.LogInformation("DB Query ({Mode}) '{Cmd}' took {Ms} ms",
                    isStoredProcedure ? "SP" : "SQL", Query, sw.ElapsedMilliseconds);
                return result;
            }
            catch (OperationCanceledException)
            {
                _logger.LogWarning("DB Query cancelled ({Mode}) '{Cmd}'",
                    isStoredProcedure ? "SP" : "SQL", Query);
                throw;
            }
            catch (SqlException ex)
            {
                _logger.LogError(ex, "SQL error in Query ({Mode}) '{Cmd}'",
                    isStoredProcedure ? "SP" : "SQL", Query);
                throw new DataAccessException("SQL error executing query.", ex);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unexpected error in Query ({Mode}) '{Cmd}'",
                    isStoredProcedure ? "SP" : "SQL", Query);
                throw new DataAccessException("Unexpected error executing query.", ex);
            }
        }
        public async Task<int> ExecuteNonQueryAsync(string Query, bool isStoredProcedure, IEnumerable<DynamicParameters>? parameters = null, int? commandTimeoutSeconds = null, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(Query))
                throw new ArgumentException("Command text / stored procedure name cannot be null or empty.", nameof(Query));
            var sw = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                await using var connection = new SqlConnection(_connectionString);
                await using var command = CreateCommand(connection, Query, isStoredProcedure, parameters, commandTimeoutSeconds);
                await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
                var affected = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                _logger.LogInformation("DB NonQuery ({Mode}) '{Cmd}' took {Ms} ms",
                    isStoredProcedure ? "SP" : "SQL", Query, sw.ElapsedMilliseconds);
                return affected;
            }
            catch (OperationCanceledException)
            {
                _logger.LogWarning("DB NonQuery cancelled ({Mode}) '{Cmd}'",
                    isStoredProcedure ? "SP" : "SQL", Query);
                throw;
            }
            catch (SqlException ex)
            {
                _logger.LogError(ex, "SQL error in NonQuery ({Mode}) '{Cmd}'",
                    isStoredProcedure ? "SP" : "SQL", Query);
                throw new DataAccessException("SQL error executing non-query.", ex);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unexpected error in NonQuery ({Mode}) '{Cmd}'",
                    isStoredProcedure ? "SP" : "SQL", Query);
                throw new DataAccessException("Unexpected error executing non-query.", ex);
            }
        }
        public async Task<TOut> ExecuteNonQueryAsync<TOut>(string Query, bool isStoredProcedure, IEnumerable<DynamicParameters>? parameters = null, int? commandTimeoutSeconds = null, CancellationToken cancellationToken = default) where TOut : new()
        {
            if (string.IsNullOrWhiteSpace(Query))
                throw new ArgumentException("Command text / stored procedure name cannot be null or empty.", nameof(Query));
            var sw = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                await using var connection = new SqlConnection(_connectionString);
                await using var command = CreateCommand(connection, Query, isStoredProcedure, parameters, commandTimeoutSeconds);
                await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
                var affected = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                var outputObj = new TOut();
                TrySetProperty(outputObj, "AffectedRows", affected);
                MapOutputParamsToObject(command.Parameters, outputObj);
                _logger.LogInformation("DB NonQuery<{Type}> ({Mode}) '{Cmd}' took {Ms} ms",
                    typeof(TOut).Name, isStoredProcedure ? "SP" : "SQL", Query, sw.ElapsedMilliseconds);
                return outputObj;
            }
            catch (OperationCanceledException)
            {
                _logger.LogWarning("DB NonQuery<{Type}> cancelled ({Mode}) '{Cmd}'",
                    typeof(TOut).Name, isStoredProcedure ? "SP" : "SQL", Query);
                throw;
            }
            catch (SqlException ex)
            {
                _logger.LogError(ex, "SQL error in NonQuery<{Type}> ({Mode}) '{Cmd}'",
                    typeof(TOut).Name, isStoredProcedure ? "SP" : "SQL", Query);
                throw new DataAccessException("SQL error executing non-query.", ex);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unexpected error in NonQuery<{Type}> ({Mode}) '{Cmd}'",
                    typeof(TOut).Name, isStoredProcedure ? "SP" : "SQL", Query);
                throw new DataAccessException("Unexpected error executing non-query.", ex);
            }
        }
        public async Task<T?> ExecuteScalarAsync<T>(string Query, bool isStoredProcedure, IEnumerable<DynamicParameters>? parameters = null, int? commandTimeoutSeconds = null, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(Query))
                throw new ArgumentException("Command text / stored procedure name cannot be null or empty.", nameof(Query));
            var sw = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                await using var connection = new SqlConnection(_connectionString);
                await using var command = CreateCommand(connection, Query, isStoredProcedure, parameters, commandTimeoutSeconds);
                await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
                var value = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
                _logger.LogInformation("DB Scalar ({Mode}) '{Cmd}' took {Ms} ms",
                    isStoredProcedure ? "SP" : "SQL", Query, sw.ElapsedMilliseconds);
                if (value is null || value is DBNull) return default;
                var targetType = Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T);
                return (T)ConvertValue(value, targetType);
            }
            catch (OperationCanceledException)
            {
                _logger.LogWarning("DB Scalar cancelled ({Mode}) '{Cmd}'",
                    isStoredProcedure ? "SP" : "SQL", Query);
                throw;
            }
            catch (SqlException ex)
            {
                _logger.LogError(ex, "SQL error in Scalar ({Mode}) '{Cmd}'",
                    isStoredProcedure ? "SP" : "SQL", Query);
                throw new DataAccessException("SQL error executing scalar.", ex);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unexpected error in Scalar ({Mode}) '{Cmd}'",
                    isStoredProcedure ? "SP" : "SQL", Query);
                throw new DataAccessException("Unexpected error executing scalar.", ex);
            }
        }
        private static SqlCommand CreateCommand(SqlConnection connection, string Query, bool isStoredProcedure, IEnumerable<DynamicParameters>? parameters, int? commandTimeoutSeconds)
        {
            var command = new SqlCommand(Query, connection)
            {
                CommandType = isStoredProcedure ? CommandType.StoredProcedure : CommandType.Text,
                CommandTimeout = commandTimeoutSeconds ?? DefaultCommandTimeoutSeconds
            };
            AddParametersStrict(command, parameters);
            return command;
        }
        public async Task<string> ExecuteQueryMultipleAsJsonAsync(string query, bool isStoredProcedure, IReadOnlyList<string>? resultSetNames = null, IEnumerable<DynamicParameters>? parameters = null, int? commandTimeoutSeconds = null, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(query))
                throw new ArgumentException("Command text / stored procedure name cannot be null or empty.", nameof(query));

            var sw = System.Diagnostics.Stopwatch.StartNew();

            try
            {
                await using var connection = new SqlConnection(_connectionString);
                await using var command = CreateCommand(
                    connection,
                    query,
                    isStoredProcedure,
                    parameters,
                    commandTimeoutSeconds);

                await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

                var result = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
                int index = 0;

                await using var reader = await command
                    .ExecuteReaderAsync(CommandBehavior.CloseConnection, cancellationToken)
                    .ConfigureAwait(false);

                do
                {
                    var rows = new List<Dictionary<string, object?>>();

                    while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                    {
                        var row = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
                        for (int i = 0; i < reader.FieldCount; i++)
                        {
                            row[reader.GetName(i)] =
                                reader.IsDBNull(i) ? null : reader.GetValue(i);
                        }
                        rows.Add(row);
                    }

                    string key =
                        resultSetNames != null && index < resultSetNames.Count
                            ? resultSetNames[index]
                            : $"resultSet{index}";

                    result[key] = rows;
                    index++;
                }
                while (await reader.NextResultAsync(cancellationToken).ConfigureAwait(false));

                _logger.LogInformation(
                    "DB MultiQuery(Named JSON) ({Mode}) '{Cmd}' took {Ms} ms",
                    isStoredProcedure ? "SP" : "SQL",
                    query,
                    sw.ElapsedMilliseconds);

                return System.Text.Json.JsonSerializer.Serialize(
                    result,
                    new System.Text.Json.JsonSerializerOptions
                    {
                        PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase
                    });
            }
            catch (OperationCanceledException)
            {
                _logger.LogWarning(
                    "DB MultiQuery(Named JSON) cancelled ({Mode}) '{Cmd}'",
                    isStoredProcedure ? "SP" : "SQL",
                    query);
                throw;
            }
            catch (SqlException ex)
            {
                _logger.LogError(ex,
                    "SQL error in MultiQuery(Named JSON) ({Mode}) '{Cmd}'",
                    isStoredProcedure ? "SP" : "SQL",
                    query);
                throw new DataAccessException("SQL error executing multi-result query.", ex);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex,
                    "Unexpected error in MultiQuery(Named JSON) ({Mode}) '{Cmd}'",
                    isStoredProcedure ? "SP" : "SQL",
                    query);
                throw new DataAccessException("Unexpected error executing multi-result query.", ex);
            }
        }


        private static void AddParametersStrict(SqlCommand command, IEnumerable<DynamicParameters>? parameters)
        {
            if (parameters is null) return;
            foreach (var p in parameters)
            {
                if (string.IsNullOrWhiteSpace(p.Name)) continue;
                var name = p.Name.StartsWith("@", StringComparison.Ordinal) ? p.Name : "@" + p.Name;
                if (!p.DbType.HasValue)
                    throw new ArgumentException($"DbType is required for parameter '{name}'.");
                var sqlParam = new SqlParameter(name, p.DbType.Value)
                {
                    Direction = p.Direction,
                    Value = p.Value ?? DBNull.Value
                };
                if (p.DbType.Value is SqlDbType.NVarChar or SqlDbType.VarChar or SqlDbType.NChar or SqlDbType.Char)
                {
                    if (!p.Size.HasValue)
                        throw new ArgumentException($"Size is required for string parameter '{name}'. Use -1 for MAX.");
                    sqlParam.Size = p.Size.Value; // -1 allowed for MAX
                }
                else if (p.Size.HasValue)
                {
                    sqlParam.Size = p.Size.Value;
                }
                if (p.DbType.Value == SqlDbType.Decimal)
                {
                    if (p.Precision.HasValue) sqlParam.Precision = p.Precision.Value;
                    if (p.Scale.HasValue) sqlParam.Scale = p.Scale.Value;
                }
                command.Parameters.Add(sqlParam);
            }
        }
        private static string BuildSchemaKey<T>(SqlDataReader reader)
        {
            var sb = new StringBuilder(256);
            sb.Append(typeof(T).FullName).Append("|");
            for (int i = 0; i < reader.FieldCount; i++)
                sb.Append(reader.GetName(i)).Append(';');
            using var sha1 = SHA1.Create();
            var hash = sha1.ComputeHash(Encoding.UTF8.GetBytes(sb.ToString()));
            return Convert.ToHexString(hash);
        }

        private static Func<SqlDataReader, T> GetOrCreateMapper<T>(SqlDataReader reader) where T : new()
        {
            var key = BuildSchemaKey<T>(reader);
            if (_mapperCache.TryGetValue(key, out var existing))
                return (Func<SqlDataReader, T>)existing;
            var mapper = BuildMapper<T>(reader);
            _mapperCache[key] = mapper;
            return mapper;
        }

        private static Func<SqlDataReader, T> BuildMapper<T>(SqlDataReader reader) where T : new()
        {
            var r = Expression.Parameter(typeof(SqlDataReader), "r");
            var obj = Expression.Variable(typeof(T), "obj");
            var expressions = new List<Expression>
            {
                Expression.Assign(obj, Expression.New(typeof(T)))
            };
            var properties = _typePropertiesCache.GetOrAdd(typeof(T), t =>
                t.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                 .Where(p => p.CanWrite)
                 .ToArray());
            var propByColName = properties.ToDictionary(
                p => p.GetCustomAttribute<ColumnAttribute>()?.Name ?? p.Name,
                p => p,
                StringComparer.OrdinalIgnoreCase);
            var isDbNull = typeof(SqlDataReader).GetMethod(nameof(SqlDataReader.IsDBNull), new[] { typeof(int) })!;
            var getValue = typeof(SqlDataReader).GetMethod(nameof(SqlDataReader.GetValue), new[] { typeof(int) })!;
            var convertValue = typeof(MicroORM).GetMethod(nameof(ConvertValue), BindingFlags.NonPublic | BindingFlags.Static)!;
            MethodInfo GetTypedMethod(Type t) => t switch
            {
                var x when x == typeof(int) => typeof(SqlDataReader).GetMethod(nameof(SqlDataReader.GetInt32), new[] { typeof(int) })!,
                var x when x == typeof(long) => typeof(SqlDataReader).GetMethod(nameof(SqlDataReader.GetInt64), new[] { typeof(int) })!,
                var x when x == typeof(short) => typeof(SqlDataReader).GetMethod(nameof(SqlDataReader.GetInt16), new[] { typeof(int) })!,
                var x when x == typeof(byte) => typeof(SqlDataReader).GetMethod(nameof(SqlDataReader.GetByte), new[] { typeof(int) })!,
                var x when x == typeof(bool) => typeof(SqlDataReader).GetMethod(nameof(SqlDataReader.GetBoolean), new[] { typeof(int) })!,
                var x when x == typeof(decimal) => typeof(SqlDataReader).GetMethod(nameof(SqlDataReader.GetDecimal), new[] { typeof(int) })!,
                var x when x == typeof(double) => typeof(SqlDataReader).GetMethod(nameof(SqlDataReader.GetDouble), new[] { typeof(int) })!,
                var x when x == typeof(float) => typeof(SqlDataReader).GetMethod(nameof(SqlDataReader.GetFloat), new[] { typeof(int) })!,
                var x when x == typeof(Guid) => typeof(SqlDataReader).GetMethod(nameof(SqlDataReader.GetGuid), new[] { typeof(int) })!,
                var x when x == typeof(DateTime) => typeof(SqlDataReader).GetMethod(nameof(SqlDataReader.GetDateTime), new[] { typeof(int) })!,
                var x when x == typeof(string) => typeof(SqlDataReader).GetMethod(nameof(SqlDataReader.GetString), new[] { typeof(int) })!,
                _ => null!
            };
            var getFieldValueGeneric = typeof(SqlDataReader).GetMethods()
                .First(m => m.Name == nameof(SqlDataReader.GetFieldValue) && m.IsGenericMethodDefinition);
            for (int i = 0; i < reader.FieldCount; i++)
            {
                var colName = reader.GetName(i);
                if (!propByColName.TryGetValue(colName, out var prop)) continue;
                var ordinal = Expression.Constant(i);
                var isNullExpr = Expression.Call(r, isDbNull, ordinal);
                var propType = prop.PropertyType;
                var underlyingNullable = Nullable.GetUnderlyingType(propType);
                var targetType = underlyingNullable ?? propType;
                Expression readExpr;
                if (targetType.IsEnum)
                {
                    var enumUnderlying = Enum.GetUnderlyingType(targetType);
                    var typed = GetTypedMethod(enumUnderlying);
                    Expression underlyingRead;
                    if (typed != null)
                        underlyingRead = Expression.Call(r, typed, ordinal);
                    else
                    {
                        var gv = Expression.Call(r, getValue, ordinal);
                        underlyingRead = Expression.Convert(
                            Expression.Call(convertValue, gv, Expression.Constant(enumUnderlying, typeof(Type))),
                            enumUnderlying);
                    }
                    var toObject = Expression.Call(typeof(Enum).GetMethod(nameof(Enum.ToObject), new[] { typeof(Type), typeof(object) })!,
                        Expression.Constant(targetType, typeof(Type)),
                        Expression.Convert(underlyingRead, typeof(object)));

                    readExpr = Expression.Convert(toObject, targetType);
                }
                else if (targetType == typeof(byte[]))
                {
                    var gf = getFieldValueGeneric.MakeGenericMethod(typeof(byte[]));
                    readExpr = Expression.Call(r, gf, ordinal);
                }
                else if (targetType == typeof(DateTimeOffset))
                {
                    var gf = getFieldValueGeneric.MakeGenericMethod(typeof(DateTimeOffset));
                    readExpr = Expression.Call(r, gf, ordinal);
                }
                else
                {
                    var typedMethod = GetTypedMethod(targetType);
                    if (typedMethod != null)
                    {
                        readExpr = Expression.Call(r, typedMethod, ordinal);
                    }
                    else
                    {
                        var gv = Expression.Call(r, getValue, ordinal);
                        var convertedObj = Expression.Call(convertValue, gv, Expression.Constant(targetType, typeof(Type)));
                        readExpr = Expression.Convert(convertedObj, targetType);
                    }
                }
                Expression assign;
                if (underlyingNullable != null)
                {
                    var asNullable = Expression.Convert(readExpr, propType);
                    assign = Expression.Assign(Expression.Property(obj, prop), asNullable);
                }
                else
                {
                    assign = Expression.Assign(Expression.Property(obj, prop), Expression.Convert(readExpr, propType));
                }

                expressions.Add(Expression.IfThen(Expression.Not(isNullExpr), assign));
            }
            expressions.Add(obj);
            var block = Expression.Block(new[] { obj }, expressions);
            return Expression.Lambda<Func<SqlDataReader, T>>(block, r).Compile();
        }
        private static void MapOutputParamsToObject(SqlParameterCollection parameters, object target)
        {
            var setters = _outputSetterCache.GetOrAdd(target.GetType(), BuildOutputSetters);
            foreach (SqlParameter p in parameters)
            {
                if (p.Direction is not (ParameterDirection.Output or ParameterDirection.InputOutput or ParameterDirection.ReturnValue))
                    continue;
                var name = p.ParameterName.TrimStart('@');
                if (!setters.TryGetValue(name, out var setter))
                    continue;
                var value = p.Value is DBNull ? null : p.Value;
                setter(target, value);
            }
        }

        private static Dictionary<string, Action<object, object?>> BuildOutputSetters(Type t)
        {
            var dict = new Dictionary<string, Action<object, object?>>(StringComparer.OrdinalIgnoreCase);
            foreach (var prop in t.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (!prop.CanWrite) continue;
                var objParam = Expression.Parameter(typeof(object), "obj");
                var valParam = Expression.Parameter(typeof(object), "val"); // we'll pass null as null object
                var typedObj = Expression.Convert(objParam, t);
                var propType = prop.PropertyType;
                var underlyingNullable = Nullable.GetUnderlyingType(propType);
                var targetType = underlyingNullable ?? propType;
                var convertValue = typeof(MicroORM).GetMethod(nameof(ConvertValue), BindingFlags.NonPublic | BindingFlags.Static)!;
                var nullCheck = Expression.Equal(valParam, Expression.Constant(null));
                var converted = Expression.Call(convertValue, valParam, Expression.Constant(targetType, typeof(Type)));
                Expression finalValue;
                if (underlyingNullable != null)
                {
                    var asUnderlying = Expression.Convert(converted, targetType);
                    finalValue = Expression.Convert(asUnderlying, propType);
                }
                else
                {
                    finalValue = Expression.Convert(converted, propType);
                }
                var assign = Expression.Assign(Expression.Property(typedObj, prop), finalValue);
                var body = Expression.IfThen(Expression.Not(nullCheck), assign);
                var lambda = Expression.Lambda<Action<object, object?>>(body, objParam, valParam).Compile();
                dict[prop.Name] = lambda;
            }
            return dict;
        }

        private static void TrySetProperty(object target, string propName, object value)
        {
            var setters = _outputSetterCache.GetOrAdd(target.GetType(), BuildOutputSetters);
            if (setters.TryGetValue(propName, out var setter))
                setter(target, value);
        }
        private static object ConvertValue(object dbValue, Type targetType)
        {
            if (dbValue is DBNull) return targetType.IsValueType ? Activator.CreateInstance(targetType)! : null!;
            if (targetType.IsEnum)
            {
                if (dbValue is string s) return Enum.Parse(targetType, s, ignoreCase: true);
                var underlying = Enum.GetUnderlyingType(targetType);
                var raw = Convert.ChangeType(dbValue, underlying, CultureInfo.InvariantCulture)!;
                return Enum.ToObject(targetType, raw);
            }
            if (targetType == typeof(Guid))
                return dbValue is Guid g ? g : Guid.Parse(dbValue.ToString()!);
            if (targetType == typeof(DateTimeOffset))
            {
                if (dbValue is DateTimeOffset dto) return dto;
                if (dbValue is DateTime dt) return new DateTimeOffset(dt);
                return DateTimeOffset.Parse(dbValue.ToString()!, CultureInfo.InvariantCulture);
            }
            if (targetType == typeof(string))
                return dbValue.ToString()!;
            if (targetType == typeof(bool))
            {
                if (dbValue is bool b) return b;
                if (dbValue is int i) return i != 0;
                return Convert.ToBoolean(dbValue, CultureInfo.InvariantCulture);
            }
            return Convert.ChangeType(dbValue, targetType, CultureInfo.InvariantCulture)!;
        }
    }
}
