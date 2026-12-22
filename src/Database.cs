using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace DevNotes
{
    internal sealed class Database : IDisposable
    {
        private const string Library = "winsqlite3.dll";
        private const int Row = 100;
        private const int Done = 101;
        private static readonly IntPtr Transient = new IntPtr(-1);
        private IntPtr handle;

        internal Database(string path)
        {
            try
            {
                Check(sqlite3_open16(path, out handle));
                Check(sqlite3_busy_timeout(handle, 3000));
                Execute("PRAGMA foreign_keys = ON");
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        internal void Execute(string sql, params object[] arguments)
        {
            using (var statement = new Statement(this, sql, arguments))
            {
                int result = sqlite3_step(statement.Handle);
                if (result != Done)
                    Check(result);
            }
        }

        internal List<T> Query<T>(string sql, Func<Statement, T> read, params object[] arguments)
        {
            var rows = new List<T>();
            using (var statement = new Statement(this, sql, arguments))
            {
                int result;
                while ((result = sqlite3_step(statement.Handle)) == Row)
                    rows.Add(read(statement));
                if (result != Done)
                    Check(result);
            }
            return rows;
        }

        internal void Transaction(Action write)
        {
            Execute("BEGIN IMMEDIATE");
            try
            {
                write();
                Execute("COMMIT");
            }
            catch
            {
                Execute("ROLLBACK");
                throw;
            }
        }

        internal void CopyTo(string path)
        {
            using (var destination = new Database(path))
            {
                IntPtr backup = sqlite3_backup_init(destination.handle, "main", handle, "main");
                if (backup == IntPtr.Zero)
                    throw destination.Error();
                int result;
                try
                {
                    result = sqlite3_backup_step(backup, -1);
                }
                finally
                {
                    sqlite3_backup_finish(backup);
                }
                if (result != Done)
                    throw destination.Error();
            }
        }

        internal long LastId { get { return sqlite3_last_insert_rowid(handle); } }
        internal int Changes { get { return sqlite3_changes(handle); } }

        public void Dispose()
        {
            if (handle == IntPtr.Zero)
                return;
            sqlite3_close(handle);
            handle = IntPtr.Zero;
        }

        private void Check(int code)
        {
            if (code != 0)
                throw Error();
        }

        private Exception Error()
        {
            var message = handle == IntPtr.Zero ? "无法打开数据库。" : Marshal.PtrToStringUni(sqlite3_errmsg16(handle));
            return new InvalidOperationException(message);
        }

        internal sealed class Statement : IDisposable
        {
            internal IntPtr Handle { get; private set; }

            internal Statement(Database database, string sql, object[] arguments)
            {
                IntPtr statement;
                int result = sqlite3_prepare16_v2(database.handle, sql, -1, out statement, IntPtr.Zero);
                Handle = statement;
                try
                {
                    database.Check(result);
                    if (sqlite3_bind_parameter_count(Handle) != arguments.Length)
                        throw new ArgumentException("SQL 参数数量错误。");

                    for (int index = 0; index < arguments.Length; index++)
                    {
                        int parameter = index + 1;
                        object value = arguments[index];
                        var text = value as string;
                        var bytes = value as byte[];
                        if (value == null)
                            result = sqlite3_bind_null(Handle, parameter);
                        else if (text != null)
                            result = sqlite3_bind_text16(Handle, parameter, text, checked(text.Length * 2), Transient);
                        else if (bytes != null)
                            result = bytes.Length == 0
                                ? sqlite3_bind_zeroblob(Handle, parameter, 0)
                                : sqlite3_bind_blob(Handle, parameter, bytes, bytes.Length, Transient);
                        else
                            result = sqlite3_bind_int64(Handle, parameter, Convert.ToInt64(value));
                        database.Check(result);
                    }
                }
                catch
                {
                    Dispose();
                    throw;
                }
            }

            internal string Text(int index)
            {
                IntPtr pointer = sqlite3_column_text16(Handle, index);
                return pointer == IntPtr.Zero ? null : Marshal.PtrToStringUni(pointer, sqlite3_column_bytes16(Handle, index) / 2);
            }

            internal long Number(int index)
            {
                return sqlite3_column_int64(Handle, index);
            }

            internal byte[] Bytes(int index)
            {
                IntPtr pointer = sqlite3_column_blob(Handle, index);
                var bytes = new byte[sqlite3_column_bytes(Handle, index)];
                if (bytes.Length > 0)
                    Marshal.Copy(pointer, bytes, 0, bytes.Length);
                return bytes;
            }

            public void Dispose()
            {
                if (Handle == IntPtr.Zero)
                    return;
                sqlite3_finalize(Handle);
                Handle = IntPtr.Zero;
            }
        }

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern int sqlite3_open16(string name, out IntPtr database);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_close(IntPtr database);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_busy_timeout(IntPtr database, int milliseconds);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr sqlite3_errmsg16(IntPtr database);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern int sqlite3_prepare16_v2(IntPtr database, string sql, int length, out IntPtr statement, IntPtr tail);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_bind_parameter_count(IntPtr statement);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_bind_null(IntPtr statement, int index);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_bind_int64(IntPtr statement, int index, long value);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern int sqlite3_bind_text16(IntPtr statement, int index, string value, int length, IntPtr destroy);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_bind_blob(IntPtr statement, int index, byte[] bytes, int length, IntPtr destroy);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_bind_zeroblob(IntPtr statement, int index, int length);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_step(IntPtr statement);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_finalize(IntPtr statement);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr sqlite3_column_text16(IntPtr statement, int index);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_column_bytes16(IntPtr statement, int index);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern long sqlite3_column_int64(IntPtr statement, int index);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr sqlite3_column_blob(IntPtr statement, int index);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_column_bytes(IntPtr statement, int index);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern long sqlite3_last_insert_rowid(IntPtr database);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_changes(IntPtr database);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr sqlite3_backup_init(IntPtr destination, string destinationName, IntPtr source, string sourceName);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_backup_step(IntPtr backup, int pages);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_backup_finish(IntPtr backup);
    }
}
