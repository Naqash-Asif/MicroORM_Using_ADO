using System.Data;

namespace MicroORM_Using_ADO
{
    public sealed class DynamicParameters
    {
        public string Name { get; }
        public object? Value { get; }
        public SqlDbType? DbType { get; }
        public int? Size { get; }
        public byte? Precision { get; }
        public byte? Scale { get; }
        public ParameterDirection Direction { get; }

        public DynamicParameters(string name, object? value, SqlDbType? dbType = null, int? size = null, byte? precision = null, byte? scale = null, ParameterDirection direction = ParameterDirection.Input)
        {
            if (string.IsNullOrWhiteSpace(name))
                throw new ArgumentException("Parameter name cannot be null or whitespace.", nameof(name));

            Name = name;
            Value = value;
            DbType = dbType;
            Size = size;
            Precision = precision;
            Scale = scale;
            Direction = direction;
        }
    }

    public sealed class DataAccessException : Exception
    {
        public DataAccessException(string message, Exception innerException)
            : base(message, innerException) { }
    }
}
