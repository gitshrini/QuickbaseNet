# Experiments

Reproducible experiments behind the article "Moving Low-Code Data Without Losing Records".
They run against a Quickbase test realm filled with synthetic data. No customer data is used.

## Run

```bash
export QB_REALM=yourrealm.quickbase.com
export QB_USER_TOKEN=...            # a user token assigned to the test app
cd experiments/QuickbaseNet.Experiments
dotnet run -c Release -- setup      # creates the app and three tables, seeds synthetic rows
dotnet run -c Release -- paging     # Lesson 1: skip += top vs. advancing by records received
dotnet run -c Release -- retry      # Lesson 2: fixed retry delay vs. Retry-After and jittered backoff
dotnet run -c Release -- upsert     # Lesson 3: batch line errors, by hand vs. renumbered
dotnet run -c Release -- keyset     # Lesson 4: offset vs. keyset paging under concurrent edits
```

Each command writes a JSON file to `experiments/results`. `setup` writes `setup.json` with the ids
the other commands use. Seeds are fixed, so the data is the same on every run.

The mapping benchmark for Lesson 5 is in `benchmarks/QuickbaseNet.Benchmarks`.
