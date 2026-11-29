using System;

// Used by LinkingTest to report unfinished exercises
public class Lab6TodoException : Exception
{
    public readonly int number;
    public Lab6TodoException(int number, string detail) : base(detail) { this.number = number; }
}
