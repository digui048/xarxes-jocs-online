using System;

namespace Lab7
{
    // Used by ReplicationTest to report unfinished exercises
    public class Lab7TodoException : Exception
    {
        public readonly int number;
        public Lab7TodoException(int number, string detail) : base(detail) { this.number = number; }
    }
}
