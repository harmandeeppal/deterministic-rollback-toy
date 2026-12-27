# Unity tests on GitHub's machines

Unity needs a licence to run, even for tests. A free Personal licence works: each job signs in to the Unity account,
takes a licence, and returns it at the end.

Older guides ask for a `.ulf` licence file. Unity no longer creates those for Personal licences, and it is not needed.

## One-time setup

1. In the repository's **Settings → Secrets and variables → Actions → Secrets**, add:
   - `UNITY_EMAIL`: the Unity account's email address
   - `UNITY_PASSWORD`: the Unity account's password
2. On the **Variables** tab of the same page, add `UNITY_CI` with the value `true`.
3. Open a pull request into `dev`, or push to one that is open. Once this workflow is on `main`, it can also be started
   by hand from **Actions → Unity Tests → Run workflow**.

If a job is killed before it returns its licence, later jobs can fail with "no available seats". Return the licence from
the Unity account, then run the job again.

Until step 2 the workflow is skipped. A skipped run means the Unity tests were **not run**, not that they passed.

## Browser demo

A pull request into `main` also builds the demo for the browser and attaches it to the run as `browser-demo`. **Try it
before merging:** the build only proves that the demo compiles. Download and unzip it, then run
`python3 -m http.server` in the folder that holds `index.html` and open <http://localhost:8000>.

Pull requests into `dev` skip the build, because it adds about 5 minutes and Unity jobs run one at a time. To build any
branch, use **Actions → Unity Tests → Run workflow**.

After the merge, the workflow builds the demo again from `main` and publishes it to [GitHub Pages](https://harmandeeppal.github.io/deterministic-rollback-toy/).

Publishing needs **Settings → Pages → Source** set to **GitHub Actions**.

## Why not a self-hosted runner

This repository is public. A self-hosted runner executes whatever a workflow says on a personal computer, and a pull
request can change the workflow. GitHub's machines are created for one job and then thrown away.
GitHub [advises against self-hosted runners for public repositories](https://docs.github.com/en/actions/reference/security/secure-use#hardening-for-self-hosted-runners).

Unity runs through [GameCI](https://game.ci/docs/github/getting-started).
