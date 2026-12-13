# Experiments

Reproducible experiments behind the article "Moving Low-Code Data Without Losing Records".
They use synthetic data only. No customer data is used.

The real runs fit the free Quickbase Builder plan: 1 MB of data per app and 1,000 API calls a
month. Each command counts the calls it makes and stops at a budget you can raise with `--budget`.
Where the free plan cannot reproduce a behavior at scale, the experiment runs against
`SimulatedQuickbase`, an in-process stand-in that follows Quickbase's documented contract. Results
from it are labeled `simulated`.

| Command | Lesson | Runs against | Approx. API calls |
| --- | --- | --- | --- |
| `setup` | all | Quickbase: two apps, 2,000 short rows and 220 wide rows | 30 |
| `paging --real` | 1, paging | Quickbase Wide table | 5 |
| `paging --simulated` | 1, paging | Simulator: 10,000 rows of 10, 50 and 200 fields, 1 MB pages | 0 |
| `retry` | 2, rate limits | Simulator enforcing 100 requests per 10 seconds | 0 |
| `upsert` | 3, batch errors | Quickbase Sync table, 1,000 rows with 10 bad ones | 12 |
| `keyset` | 4, sync under edits | Quickbase Sync table, 3 trials of offset and keyset paging | 200 |

## Run

```bash
export QB_REALM=yourrealm.quickbase.com
export QB_USER_TOKEN=...            # or leave unset when a proxy injects the Authorization header
cd experiments/QuickbaseNet.Experiments
dotnet run -c Release -- setup
dotnet run -c Release -- paging
dotnet run -c Release -- retry
dotnet run -c Release -- upsert
dotnet run -c Release -- keyset
```

Each command writes a JSON file to `experiments/results`. Seeds are fixed, so the data is the
same on every run. The mapping benchmark for Lesson 5 is in `benchmarks/QuickbaseNet.Benchmarks`.
