using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace ModbusScan.BACnet.Types
{
    public class BacNetInt
    {
        public int Value { get; set; }

        public BacNetInt()
        {}

        public BacNetInt(int value)
        {
            Value = value;
        }

        public BacNetInt(byte[] apdu, int startIndex, int length, ref int len)
        {
            if (length > 4)
                throw new Exception("Length must be not greater then 4.");            
            if (apdu.Length - startIndex < length)
                throw new Exception("Byte array length must be greater then " + (startIndex + length).ToString() + ".");            
            for (int i = 0; i < length;i++)
            {
                Value |= (apdu[startIndex + i] << 8 * (length - 1 - i));
            }
            len += length;
        }

        public int GetLength()
        {
            if (Value >= -128 && Value <= 127) return 1;
            if (Value >= -32768 && Value <= 32767) return 2;
            if (Value >= -8388608 && Value <= 8388607) return 3;
            return 4;
        }

        public byte[] GetBytes()
        {
            byte[] res = new byte[GetLength()];
            for (int i = 0;i < res.Length;i++)
            {
                res[res.Length - 1 - i] = (byte) ((Value << (3 - i)*8) >> 24);
            }
            return res;
        }
    }
}
