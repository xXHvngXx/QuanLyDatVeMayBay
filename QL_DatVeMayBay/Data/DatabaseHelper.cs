using Microsoft.Data.SqlClient;
using System.Data;
using QL_DatVeMayBay.Models;

namespace QL_DatVeMayBay.Data
{
    public static class DatabaseHelper
    {
        private static string _connectionString = string.Empty;

        public static void Initialize(IConfiguration configuration)
        {
            _connectionString = configuration.GetConnectionString("DefaultConnection")
                ?? throw new InvalidOperationException("Chưa cấu hình DefaultConnection trong appsettings.json");
        }

        public static DataTable ExecuteQuery(string query, CommandType cmdType = CommandType.Text, params SqlParameter[] parameters)
        {
            DataTable dt = new DataTable();
            using SqlConnection conn = new SqlConnection(_connectionString);
            using SqlCommand cmd = new SqlCommand(query, conn);
            cmd.CommandType = cmdType;

            if (parameters != null && parameters.Length > 0)
                cmd.Parameters.AddRange(parameters);

            using SqlDataAdapter adapter = new SqlDataAdapter(cmd);
            adapter.Fill(dt);
            return dt;
        }

        public static PagedResult QueryPage(string query, int page, int pageSize, params SqlParameter[] parameters)
        {
            pageSize = pageSize is 10 or 20 or 50 ? pageSize : 20;
            query = query.Trim().TrimEnd(';');
            int orderBy = query.LastIndexOf("ORDER BY", StringComparison.OrdinalIgnoreCase);
            var countParameters = parameters.Select(p => (SqlParameter)((ICloneable)p).Clone()).ToArray();
            int total = Convert.ToInt32(ExecuteScalar(
                $"SELECT COUNT(*) FROM ({query[..orderBy]}) AS PagedRows;", CommandType.Text, countParameters));
            int lastPage = Math.Max(1, (int)Math.Ceiling((double)total / pageSize));
            page = Math.Clamp(page, 1, lastPage);
            var rows = ExecuteQuery(query + " OFFSET @PageOffset ROWS FETCH NEXT @PageSize ROWS ONLY;",
                CommandType.Text, [.. parameters, new SqlParameter("@PageOffset", (page - 1) * pageSize),
                    new SqlParameter("@PageSize", pageSize)]);
            return new PagedResult(rows, page, pageSize, total);
        }

        public static int ExecuteNonQuery(string query, CommandType cmdType = CommandType.Text, params SqlParameter[] parameters)
        {
            using SqlConnection conn = new SqlConnection(_connectionString);
            using SqlCommand cmd = new SqlCommand(query, conn);
            cmd.CommandType = cmdType;

            if (parameters != null && parameters.Length > 0)
                cmd.Parameters.AddRange(parameters);

            conn.Open();
            return cmd.ExecuteNonQuery();
        }

        public static object? ExecuteScalar(string query, CommandType cmdType = CommandType.Text, params SqlParameter[] parameters)
        {
            using SqlConnection conn = new SqlConnection(_connectionString);
            using SqlCommand cmd = new SqlCommand(query, conn);
            cmd.CommandType = cmdType;

            if (parameters != null && parameters.Length > 0)
                cmd.Parameters.AddRange(parameters);

            conn.Open();
            return cmd.ExecuteScalar();
        }

        /// <summary>
        /// Tạo tham số Table-Valued Parameter cho kiểu ChiTietDatVe_Type trong SQL Server
        /// </summary>
        public static SqlParameter CreateTableParameter(string paramName, string typeName, DataTable tableData)
        {
            return new SqlParameter(paramName, SqlDbType.Structured)
            {
                TypeName = typeName,
                Value = tableData
            };
        }
    }
}