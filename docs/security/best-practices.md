# Security practices for public Windows previews

James Maes maintains this assessment. Reviewed 17 December 2026. Reassess before the first stable release, before each minor or major release and by 17 March 2027.

## Enrollment

[OpenSSF Best Practices](https://www.bestpractices.dev/en/projects/new) enrollment is pending. The [release checklist](https://git.kof22.com/KofTwentyTwo/Unda22/issues/31) tracks the outstanding [K22-REPO-12 requirement](https://git.kof22.com/KofTwentyTwo/standards/src/tag/v1.2.1/standards/repository.md). Record the verified project URL in [assurance.json](assurance.json), link its badge in the README and review each [passing criterion](https://www.bestpractices.dev/en/criteria/0) with the maintainer. There is no current claim of a badge or passing score.

## Evidence for review

| Area | Evidence | Remaining work |
| --- | --- | --- |
| Public source and participation | [MIT license](../../LICENSE), [build guide](../../BUILDING.md), [contribution process](../../CONTRIBUTING.md) and [public issues](https://git.kof22.com/KofTwentyTwo/Unda22/issues) | Verify the build guide on a clean machine. |
| Reporting and response | [Private reporting address and response targets](../../SECURITY.md) | Document the stable support window before 1.0. |
| Tests and review | [Windows verification](../Windows-verification.md), [input mutation tests](fuzzing.md) and [repository checks](../../.gitea/workflows/checks.yaml) | Complete the [signed test matrix](../Windows-release-review.md) on both Windows machines. |
| Release integrity | [Threat model](threat-model.md), [release workflow](../../.gitea/workflows/release.yaml), [signed Alpha 6](https://git.kof22.com/KofTwentyTwo/Unda22/releases/tag/v1.0.0-alpha.6) and [Nightly](https://git.kof22.com/KofTwentyTwo/Unda22/releases/tag/v1.0.0-nightly.20261218) | Verify installed upgrades, failure recovery and removal on both release machines. |
