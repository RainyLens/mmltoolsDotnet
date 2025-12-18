# 벤치마크 / 성능 측정

이 문서는 `mml-tools`의 렌더/파서 성능을 측정하는 방법을 정리합니다.

- JIT 성능 측정: BenchmarkDotNet (`src/benchmarks`)
- AOT 성능 측정: NativeAOT publish + 자체 하네스 (`src/aotbench`)

> 주의: 레포 루트의 `*.dls` 파일은 기본적으로 gitignore 대상입니다. 로컬에서 벤치를 돌리려면 DLS 샘플(예: `MSXspirit01.dls`)을 레포 루트에 두어야 합니다.

---

## BenchmarkDotNet (JIT)

프로젝트: `src/benchmarks/mmltools.benchmarks.csproj`

### 실행 예시

- 렌더 벤치만 필터링
  - `--filter *SynthRenderBenchmarks*`

- stats(동시발음 추정치) 출력
  - `--stats`

`--stats`는 BenchmarkDotNet의 별도 프로세스 실행 특성 때문에 환경변수로 전달됩니다(내부적으로 `MMLTOOLS_BENCH_STATS=1`).

### stats 해석(간단)

출력 예:

- `EnsembleMax/Avg`: chunk 시작 시점의 "총 active voices" (현재 믹서 상태 스냅샷)
- `PartMax/Avg`: 믹서 호출 단위에서 관측된 active voices (현재 벤치에선 파트=1)

단일 파트 벤치는 polyphony가 낮을 수 있으므로(예: Avg 3 전후) 실제 합주 시나리오를 대표하지 않습니다.

---

## NativeAOT 하네스 (AOT)

프로젝트: `src/aotbench/mmltools.aotbench.csproj`

### 목적

BenchmarkDotNet의 NativeAOT 지원이 `net10.0` 타겟과 직접 맞지 않는 경우를 대비해,
`dotnet publish /p:PublishAot=true`로 빌드한 실행 파일에서 렌더 루프를 직접 타이밍합니다.

### 주요 옵션

- `--seconds=90,180,300`
- `--warmup=5`
- `--iterations=30`
- `--measure=engine|wav-null|wav-file`
- `--parts=15` (각 part = 3채널)
- `--voices-per-part=32`
- `--stats`

### 워크로드 의미

- `parts`: 합주 파트 수(각 파트는 3채널 MML을 가진다고 가정)
- `voices-per-part`: 파트별 믹서의 최대 동시발음 수

### stats 해석

- `PartMax/Avg`: "파트별 믹서" 관점의 active voices 통계(믹서 호출 단위)
- `EnsembleMax/Avg`: chunk 단위로 합산한 "합주 전체" active voices 통계

합주 부하를 높이면 `EnsembleAvg/Max`가 유의미하게 증가해야 정상입니다.

---

## 커밋된 벤치 결과 파일

BenchmarkDotNet이 생성하는 `BenchmarkDotNet.Artifacts/`는 기본적으로 커밋하지 않습니다(`.gitignore`).

