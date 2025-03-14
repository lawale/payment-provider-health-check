# Changelog

All notable changes to this project will be documented in this file.

## [0.1.0] - 2026-02-15

### Added
- Provider health scoring engine with weighted composite scores (success rate, latency, error rate, availability)
- Stepped scoring functions matching payment industry thresholds
- Declined transaction exclusion from health calculations
- In-memory health metrics store with sliding window support
- Latency percentile calculation (P50, P95, P99)
- 4-state payment circuit breaker (Closed, Open, HalfOpen, Recovering)
- Gradual recovery ramp (10% -> 25% -> 50% -> 100%)
- Exponential backoff for circuit open duration
- Failure category filtering (only infrastructure errors trip breaker)
- Provider registry with capability-based eligibility filtering
- 4 routing strategies: Priority, WeightedHealth, RoundRobinWeighted, LowestCost
- Payment router with fallback chain support
- ASP.NET Core DI extensions
- Sample console application with simulated provider scenarios
