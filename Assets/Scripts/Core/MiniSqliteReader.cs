using System;
using System.Collections.Generic;
using System.IO;

namespace Canasta.Core
{
    /// <summary>
    /// A minimal, dependency-free reader for a small slice of the SQLite file format -
    /// just enough to scan a table b-tree (leaf and interior pages) and read back each
    /// row's column values. Written because Mono.Data.Sqlite, the usual zero-plugin way
    /// to read SQLite from Unity's Mono scripting backend, isn't actually present in
    /// this project's Unity version ("The type or namespace name 'Data' does not exist
    /// in the namespace 'Mono'") - and adding a native sqlite3 plugin binary isn't
    /// something that can be done from this sandbox. This avoids both problems by
    /// parsing the .db file's bytes directly; it's pure managed C# with no native or
    /// ADO.NET dependency, so it should compile under any scripting backend.
    ///
    /// Deliberately narrow: table b-trees only (no indexes, no WITHOUT ROWID tables),
    /// and no overflow-page support (fine for short config strings like a version
    /// number - a value that actually needs an overflow page, roughly 1300+ bytes on
    /// a default 4096-byte page size, isn't supported and is skipped rather than
    /// misread). That's enough to read back a small config table like tblConfigs
    /// without implementing (or depending on) a full SQLite engine.
    /// </summary>
    public static class MiniSqliteReader
    {
        /// <summary>
        /// Scans every row of the named table (via sqlite_master -> root page lookup,
        /// then a recursive page walk) and returns the column values of the first row
        /// where keyColumnIndex's text value equals keyValue, or null if the table or
        /// a matching row isn't found. Column 0 is the rowid itself whenever a column
        /// is declared INTEGER PRIMARY KEY (SQLite stores it as a NULL alias in the
        /// record and keeps the real value only as the cell's rowid).
        /// </summary>
        public static object[] FindRowByTextColumn(string dbPath, string tableName, int keyColumnIndex, string keyValue)
        {
            byte[] data = File.ReadAllBytes(dbPath);
            int pageSize = ReadPageSize(data);

            int? tableRootPage = FindTableRootPage(data, pageSize, tableName);
            if (tableRootPage == null) return null;

            object[] found = null;
            WalkTablePages(data, pageSize, tableRootPage.Value, (rowid, columns) =>
            {
                if (keyColumnIndex < columns.Length && (columns[keyColumnIndex] as string) == keyValue)
                {
                    found = columns;
                    return true; // stop walking - found it
                }
                return false;
            });

            return found;
        }

        private static int? FindTableRootPage(byte[] data, int pageSize, string tableName)
        {
            // sqlite_master's root is always page 1, columns are
            // (type, name, tbl_name, rootpage, sql).
            int? rootPage = null;
            WalkTablePages(data, pageSize, 1, (rowid, columns) =>
            {
                if (columns.Length >= 4
                    && (columns[0] as string) == "table"
                    && (columns[1] as string) == tableName)
                {
                    rootPage = Convert.ToInt32(columns[3]);
                    return true;
                }
                return false;
            });
            return rootPage;
        }

        private static int ReadPageSize(byte[] data)
        {
            int raw = (data[16] << 8) | data[17];
            return raw == 1 ? 65536 : raw;
        }

        /// <summary>
        /// Recursively walks a table b-tree starting at pageNumber, invoking onRow for
        /// every leaf cell (in page order, not sorted by rowid) until onRow returns
        /// true (found) or every page has been visited.
        /// </summary>
        private static bool WalkTablePages(byte[] data, int pageSize, int pageNumber, Func<long, object[], bool> onRow)
        {
            int absoluteStart = (pageNumber - 1) * pageSize;
            int btreeHeaderStart = absoluteStart + (pageNumber == 1 ? 100 : 0);

            byte pageType = data[btreeHeaderStart];
            int cellCount = (data[btreeHeaderStart + 3] << 8) | data[btreeHeaderStart + 4];

            bool isInterior = pageType == 0x05;
            bool isLeaf = pageType == 0x0d;
            if (!isInterior && !isLeaf) return false; // not a table b-tree page - unsupported, bail quietly

            int pointerArrayStart = btreeHeaderStart + (isInterior ? 12 : 8);

            for (int i = 0; i < cellCount; i++)
            {
                int pointerOffset = pointerArrayStart + i * 2;
                int cellOffset = absoluteStart + ((data[pointerOffset] << 8) | data[pointerOffset + 1]);

                if (isInterior)
                {
                    int childPage = (data[cellOffset] << 24) | (data[cellOffset + 1] << 16)
                                     | (data[cellOffset + 2] << 8) | data[cellOffset + 3];
                    if (WalkTablePages(data, pageSize, childPage, onRow)) return true;
                }
                else
                {
                    int pos = cellOffset;
                    long payloadLength = ReadVarint(data, ref pos);
                    long rowid = ReadVarint(data, ref pos);

                    // No overflow-page handling - payloadLength is trusted as fully
                    // local, which holds for the short strings this reader is for.
                    object[] columns = ParseRecord(data, pos, (int)payloadLength, rowid);
                    if (onRow(rowid, columns)) return true;
                }
            }

            if (isInterior)
            {
                int rightMostChild = (data[btreeHeaderStart + 8] << 24) | (data[btreeHeaderStart + 9] << 16)
                                      | (data[btreeHeaderStart + 10] << 8) | data[btreeHeaderStart + 11];
                if (WalkTablePages(data, pageSize, rightMostChild, onRow)) return true;
            }

            return false;
        }

        private static object[] ParseRecord(byte[] data, int recordStart, int recordLength, long rowid)
        {
            int pos = recordStart;
            long headerLength = ReadVarint(data, ref pos);
            int headerEnd = recordStart + (int)headerLength;

            var serialTypes = new List<long>();
            while (pos < headerEnd)
            {
                serialTypes.Add(ReadVarint(data, ref pos));
            }

            var values = new object[serialTypes.Count];
            int bodyPos = headerEnd;
            for (int i = 0; i < serialTypes.Count; i++)
            {
                long serialType = serialTypes[i];
                values[i] = ReadSerialValue(data, ref bodyPos, serialType, rowid);
            }

            return values;
        }

        /// <summary>Decodes one column value per the SQLite record serial-type code -
        /// see "Serial Type Codes" in the SQLite file format spec.</summary>
        private static object ReadSerialValue(byte[] data, ref int pos, long serialType, long rowid)
        {
            switch (serialType)
            {
                case 0:
                    // NULL - normally means "no value stored", but for an INTEGER
                    // PRIMARY KEY column SQLite stores NULL here and keeps the real
                    // value as the cell's rowid instead, so surface that.
                    return rowid;
                case 1: { long v = ReadBigEndianInt(data, pos, 1, signExtend: true); pos += 1; return v; }
                case 2: { long v = ReadBigEndianInt(data, pos, 2, signExtend: true); pos += 2; return v; }
                case 3: { long v = ReadBigEndianInt(data, pos, 3, signExtend: true); pos += 3; return v; }
                case 4: { long v = ReadBigEndianInt(data, pos, 4, signExtend: true); pos += 4; return v; }
                case 5: { long v = ReadBigEndianInt(data, pos, 6, signExtend: true); pos += 6; return v; }
                case 6: { long v = ReadBigEndianInt(data, pos, 8, signExtend: true); pos += 8; return v; }
                case 7: { double d = BitConverter.Int64BitsToDouble(ReadBigEndianInt(data, pos, 8, false)); pos += 8; return d; }
                case 8: return 0L;
                case 9: return 1L;
                case 10:
                case 11:
                    return null; // reserved, unused by SQLite itself
                default:
                    if (serialType >= 12 && serialType % 2 == 0)
                    {
                        int len = (int)((serialType - 12) / 2);
                        byte[] blob = new byte[len];
                        Array.Copy(data, pos, blob, 0, len);
                        pos += len;
                        return blob;
                    }
                    else
                    {
                        int len = (int)((serialType - 13) / 2);
                        string s = System.Text.Encoding.UTF8.GetString(data, pos, len);
                        pos += len;
                        return s;
                    }
            }
        }

        private static long ReadBigEndianInt(byte[] data, int offset, int byteCount, bool signExtend)
        {
            long value = 0;
            for (int i = 0; i < byteCount; i++)
            {
                value = (value << 8) | data[offset + i];
            }
            if (signExtend && byteCount < 8)
            {
                long signBit = 1L << (byteCount * 8 - 1);
                if ((value & signBit) != 0)
                {
                    value -= 1L << (byteCount * 8);
                }
            }
            return value;
        }

        /// <summary>SQLite varint: big-endian, 7 usable bits per byte (high bit =
        /// continuation), up to 9 bytes (the 9th contributes all 8 of its bits).</summary>
        private static long ReadVarint(byte[] data, ref int pos)
        {
            long result = 0;
            for (int i = 0; i < 8; i++)
            {
                byte b = data[pos++];
                result = (result << 7) | (uint)(b & 0x7f);
                if ((b & 0x80) == 0) return result;
            }
            // 9th byte contributes all 8 bits, no continuation bit.
            result = (result << 8) | data[pos++];
            return result;
        }
    }
}
