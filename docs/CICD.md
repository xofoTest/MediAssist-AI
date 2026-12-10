# CI/CD

This repository is deployed by XOFO through GitHub Actions. XOFO never builds or deploys anything itself: it reads the
pull request's checks and starts `deploy.yml` for each environment.

| File | Runs on | What it does |
|---|---|---|
| `.github/workflows/ci.yml` | every pull request | The `test` check: install Python development dependencies, run pytest and compile the Python application |
| `.github/workflows/deploy.yml` | XOFO's dispatch (or **Run workflow** by hand) | Checks out the commit XOFO names, installs Python runtime dependencies, validates the app, and stands in for a deployment |

Nothing is really deployed: each environment's address is a public stand-in, so its health check passes.

## Set up in XOFO

1. **Organization Admin → Integrations:** connect GitHub with a fine-grained token for this repository with
   **Contents** and **Pull requests** (read and write) and **Actions** (read and write).
2. **Product Owner → the project → Settings → Environments → Edit:**

   | Environment | URL | Health path | Deploy workflow |
   |---|---|---|---|
   | QA | `https://example.com` | `/` | `deploy.yml` |
   | Staging | `https://example.com` | `/` | `deploy.yml` |
   | Production | `https://example.com` | `/` | `deploy.yml` |

3. **Pipeline readiness** should then say `deploy.yml` on `main` can deploy QA, Staging and Production.

## Required checks

Only a check that `main` *requires* holds Code Review. This repository is private on a free plan, where GitHub offers no
branch protection or rulesets, so `test` shows on each run but holds nothing, and Pipeline readiness keeps an amber line
for it. To test the hold, make the repository public (or move it to a paid plan) and add a rule on `main` under
**Settings → Branches** requiring `test`.

## Making a deployment fail on purpose

Set the repository variable `XOFO_FAIL_DEPLOY` (**Settings → Secrets and variables → Actions → Variables**) to the
environments that should fail, comma-separated: `qa`, `staging`, `production`. The **Deploy** step then fails, which XOFO
reports with a **Retry**. Delete the variable, then Retry, to see the same commit deploy.

To make CI fail, push a change that breaks a test, or add `exit 1` to a step of `ci.yml` on the run's branch.

To test a health failure and rollback, set an environment's health path in XOFO to `/nope` (example.com answers 404).

## Running a deployment by hand

**Actions → Deploy → Run workflow** with `environment` (`qa`, `staging` or `production`), `sha` (a commit on this
repository) and any `xofo_deployment` label, for example `manual-1`. XOFO does not track a run it did not start.
