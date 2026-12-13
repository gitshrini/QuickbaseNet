```

BenchmarkDotNet v0.15.8, Linux Ubuntu 24.04.5 LTS (Noble Numbat)
Intel Xeon Processor 2.10GHz, 1 CPU, 4 logical and 4 physical cores
.NET SDK 10.0.405
  [Host]     : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v4
  DefaultJob : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v4


```
| Method          | Count | Mean       | Error    | StdDev   | Ratio | RatioSD | Gen0   | Allocated  | Alloc Ratio |
|---------------- |------ |-----------:|---------:|---------:|------:|--------:|-------:|-----------:|------------:|
| ReadGenerated   | 1000  |   728.2 μs | 11.06 μs |  9.81 μs |  1.00 |    0.02 | 2.9297 |  476.56 KB |        1.00 |
| ReadReflection  | 1000  | 1,593.2 μs | 31.85 μs | 31.28 μs |  2.19 |    0.05 | 5.8594 |   812.5 KB |        1.70 |
| WriteGenerated  | 1000  |   276.4 μs |  5.52 μs |  6.36 μs |  0.38 |    0.01 | 8.3008 | 1164.06 KB |        2.44 |
| WriteReflection | 1000  |   461.7 μs |  8.96 μs | 10.32 μs |  0.63 |    0.02 | 9.7656 | 1320.31 KB |        2.77 |
