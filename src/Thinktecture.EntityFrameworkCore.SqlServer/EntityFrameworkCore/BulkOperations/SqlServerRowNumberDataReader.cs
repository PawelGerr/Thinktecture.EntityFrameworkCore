using System.Data;
using System.Diagnostics.CodeAnalysis;
using Thinktecture.EntityFrameworkCore.BulkOperations.Internal;
using Thinktecture.EntityFrameworkCore.Data;

namespace Thinktecture.EntityFrameworkCore.BulkOperations;

/// <summary>
/// Adds the zero-based position of the current entity as the last field to the fields of an <see cref="IEntityDataReader"/>.
/// </summary>
/// <param name="reader">The reader of the entities.</param>
[SuppressMessage("Usage", "EF1001", MessageId = "Internal EF Core API usage.")]
internal sealed class SqlServerRowNumberDataReader(IEntityDataReader reader) : IDataReader
{
   private readonly int _rowNumberOrdinal = reader.FieldCount;

   public int FieldCount => _rowNumberOrdinal + 1;

   public object GetValue(int i) => i == _rowNumberOrdinal ? reader.RowsRead - 1 : reader.GetValue(i);
   public bool IsDBNull(int i) => i != _rowNumberOrdinal && reader.IsDBNull(i);
   public int GetInt32(int i) => i == _rowNumberOrdinal ? reader.RowsRead - 1 : reader.GetInt32(i);
   public string GetName(int i) => i == _rowNumberOrdinal ? BulkOperationOutputRowNumber.ColumnName : reader.GetName(i);
   public Type GetFieldType(int i) => i == _rowNumberOrdinal ? typeof(int) : reader.GetFieldType(i);

   public object this[int i] => reader[i];
   public object this[string name] => reader[name];
   public int Depth => reader.Depth;
   public int RecordsAffected => reader.RecordsAffected;
   public bool IsClosed => reader.IsClosed;
   public bool Read() => reader.Read();
   public bool NextResult() => reader.NextResult();
   public void Close() => reader.Close();
   public void Dispose() => reader.Dispose();
   public DataTable? GetSchemaTable() => reader.GetSchemaTable();
   public string GetDataTypeName(int i) => reader.GetDataTypeName(i);
   public int GetValues(object[] values) => reader.GetValues(values);
   public int GetOrdinal(string name) => reader.GetOrdinal(name);
   public bool GetBoolean(int i) => reader.GetBoolean(i);
   public byte GetByte(int i) => reader.GetByte(i);
   public long GetBytes(int i, long fieldOffset, byte[]? buffer, int bufferoffset, int length) => reader.GetBytes(i, fieldOffset, buffer, bufferoffset, length);
   public char GetChar(int i) => reader.GetChar(i);
   public long GetChars(int i, long fieldoffset, char[]? buffer, int bufferoffset, int length) => reader.GetChars(i, fieldoffset, buffer, bufferoffset, length);
   public Guid GetGuid(int i) => reader.GetGuid(i);
   public short GetInt16(int i) => reader.GetInt16(i);
   public long GetInt64(int i) => reader.GetInt64(i);
   public float GetFloat(int i) => reader.GetFloat(i);
   public double GetDouble(int i) => reader.GetDouble(i);
   public string GetString(int i) => reader.GetString(i);
   public decimal GetDecimal(int i) => reader.GetDecimal(i);
   public DateTime GetDateTime(int i) => reader.GetDateTime(i);
   public IDataReader GetData(int i) => reader.GetData(i);
}
