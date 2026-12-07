# Cellular Life: benchmark, report and removal-table tools (agent F)

## Benchmark: throughput on the `placeholder` fixture, not a biological result

Measured 7 Dec 2026 on branch `cell/bench` after a clean Release build (`--no-incremental`). Machine: AMD Ryzen 7 5800X, 8 physical cores, 16 logical processors, Windows 11, .NET 10.0.12. The adult fixture (`[Fixture(1)] "adult"`, agent I) was not registered yet, so the bench ran on the kernel placeholder body: the 3,000-cell adult placement with placeholder types. It switches to the adult body automatically once that fixture exists; re-run the command below then.

Each body: scenario S01, a 1-day untimed warm-up, then 30 timed days. One thread per body; bodies share only the immutable registry. Each row runs in its own process.

| Bodies | Cells | Wall s (30 d) | Body-ticks/s | Sim days/s (all) | Days/s per body | Efficiency | Managed MB | Working set MB | Peak WS MB | Alloc in timed loop, max B/body | Gen0 | Ledgers | Parallel = alone |
|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---|
| 1 | 3,000 | 4.11 | 10,520 | 7.31 | 7.31 | 1.00 | 1.5 | 30.0 | 30.0 | 0 | 0 | 1/1 | |
| 2 | 6,000 | 3.96 | 21,802 | 15.14 | 7.57 | 1.04 | 2.0 | 30.3 | 30.9 | 0 | 0 | 2/2 | |
| 4 | 12,000 | 4.10 | 42,119 | 29.25 | 7.31 | 1.00 | 3.1 | 31.8 | 32.1 | 0 | 0 | 4/4 | |
| 8 | 24,000 | 4.24 | 81,548 | 56.63 | 7.08 | 0.97 | 5.3 | 34.8 | 34.8 | 0 | 0 | 8/8 | |
| 16 | 48,000 | 7.08 | 97,664 | 67.82 | 4.24 | 0.58 | 9.2 | 39.2 | 39.3 | 0 | 0 | 16/16 | |
| 32 | 96,000 | 15.04 | 91,921 | 63.83 | 1.99 | 0.27 | 18.0 | 44.9 | 44.9 | 0 | 0 | 32/32 | 32/32 equal |

Efficiency = body-ticks/s at N divided by N times body-ticks/s at 1. "Parallel = alone": every one of the 32 bodies was re-run alone on one thread and all 31 day-end hashes matched (the smaller rows were not verified in this table; the suite verifies 8 bodies on every run).

Reading it:
- **P1** one body, 30 days: 4.11 s (target at most 20 s): **met**.
- **P2** 32 bodies, 30 days: 15.04 s (target at most 120 s): **met**.
- **P3** the table: **met** (this table).
- **P4** no allocation in the tick loop at steady state: **met** on the placeholder: 0 bytes per body in the timed loop at every row; tests allow at most 1 KB in 600 ticks, alone and with 4 bodies in parallel.
- **P5** labelled as throughput on the named fixture: **met**.
- Scaling is near linear up to 8 bodies (one per physical core). At 16 the second hardware thread of each core adds about 20 % throughput, and at 32 (two threads per logical processor) total throughput is flat (92k body-ticks/s). The work is memory-light (about 0.5 MB managed per body), so the limit is core count, not memory.

Files: `out/cell/bench/bench-table.md`, `out/cell/bench/bench-table.csv` (not committed; regenerate with the command below).

## Commands

```
dotnet build DotNet/Cell.sln -c Release --no-incremental
set E=DotNet\Cell.Run\bin\Release\net10.0\cell-run.exe

%E% bench                                   # one body, 30 days (as before)
%E% bench --bodies 32 --verify              # 32 bodies in parallel, then each alone: hashes compared
%E% bench --table                           # rows 1,2,4,8,16,32 -> out/cell/bench/bench-table.md + .csv (verifies the 32 row)
%E% report --scenario 1 --seed 1 --days 30  # -> out/cell/<fixture>-s1-seed1-30d/report.html + CSV
%E% run --scenario 4 --seed 1 --out out/cell/s04 --check   # same files from run; --check compares with an unrecorded run
%E% ablate                                  # removal table -> out/cell/ablate/ablate.md + ablate.csv
```

`--fixture <name>` selects the body (`bench`, `report`, `ablate` default to `adult` when registered, else `placeholder`; `run` keeps `placeholder`). `--fixture budget-partial` is a runner-only diagnostic world (every registered adult type from its budget, no clamps; DECISIONS F7) used to exercise the report and removal code before the adult fixture exists. Nothing measured on it is acceptance evidence.

## The HTML report

`report.html` is static and self-contained (inline CSS and SVG, no scripts, fonts or network). Sections: organism status and death cause; the acceptance lines for the run's scenario with measured values (S01: B1-B5; S02: C2; S03: C3; S04: C4a or, at 0 % air, C4b; S05: C5; S06: C6; S07: C7; always A1-A3); glucose, arterial O2, urea and body water as percent of day 0 with the designed normal band shaded and the share of ticks in band after day 2; lactate, stored fat and glycogen; breathing and heart work; pathogen load (when present); BodySurface and Urine water per hour; population per type (small multiples); births and deaths per day by cause (charts and tables); ledger residuals and hash per day; scenario events (also marked on every time axis, with organism death). CSV beside it: `series.csv` (hourly), `population.csv`, `daily.csv`, `events.csv`, `lines.csv`.

The recorder is a read-only `OnTick` observer with arrays allocated once (DECISIONS F4). Measures and their definitions: DECISIONS F5. Lines that a run cannot show (event missing, run too short, type absent) say `n/a` and why.

## The removal table

`cell-run ablate` runs, for each ACCEPTANCE removal row whose type exists in the fixture and whose scenario is registered, a removal run (all cells of the type removed at tick 60) and the unmodified control with the same seed; it measures the stated signature in both, and the row is met only when the removal run shows it and the control does not. Rows that cannot run are `n/a` with the reason. Types present in the fixture but without a row get a generic removal-versus-control table. Measurement choices: DECISIONS F6.

On the placeholder all 19 rows are n/a (it has none of the adult types). On `budget-partial` (diagnostic only) the runner ran 11 rows; that world dies by itself within the first day (no fuel loop yet), so the controls fail too and the rows say so. That run exercised the code paths, nothing more.
