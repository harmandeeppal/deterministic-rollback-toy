# Unity tests on GitHub's machines

Unity needs a licence to run, even for tests. A free Personal licence works. The full Unity Editor does not need to be
installed locally: Unity Hub is enough to create the licence file.

## One-time setup

1. Install Unity Hub and sign in.
2. In **Preferences → Licenses**, click **Add** and choose **Get a free personal license**. Do this even if a licence
   is already listed, because it is what creates the file.
3. In the repository's **Settings → Secrets and variables → Actions → Secrets**, add:
   - `UNITY_LICENSE`: the full contents of `C:\ProgramData\Unity\Unity_lic.ulf`
   - `UNITY_EMAIL`: the Unity account's email address
   - `UNITY_PASSWORD`: the Unity account's password
4. On the **Variables** tab of the same page, add `UNITY_CI` with the value `true`.
5. Open a pull request into `dev`, or push to one that is open. Once this workflow is on `main`, it can also be started by hand from
   **Actions → Unity Tests → Run workflow**.

Never commit the licence file or paste it into an issue, pull request or chat.

Until step 4 the workflow is skipped. A skipped run means the Unity tests were **not run**, not that they passed.

## Browser demo

After a merge into `dev` or `main`, the workflow builds the demo for the browser and attaches it to the run as
`browser-demo`. It is not published anywhere yet.

## Why not a self-hosted runner

This repository is public. A self-hosted runner executes whatever a workflow says on a personal computer, and a pull
request can change the workflow. GitHub's machines are created for one job and then thrown away.
GitHub [advises against self-hosted runners for public repositories](https://docs.github.com/en/actions/reference/security/secure-use#hardening-for-self-hosted-runners).

Steps follow the [GameCI activation guide](https://game.ci/docs/github/activation).
