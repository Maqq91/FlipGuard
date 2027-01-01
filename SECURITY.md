# Security

FlipGuard runs with administrator rights, so problems that let another program use those rights matter most.

Please report them privately: **Security** tab of this repository, **Report a vulnerability**. Only the newest release gets fixes.

## What is protected, and how

- PresentMon is pinned to one release by size and SHA-256. The file is checked before every start and stays locked against changes while it runs.
- The copy that starts with Windows lives in `C:\Program Files`, where ordinary programs cannot write. Only FlipGuard's own files are copied there.
- Native libraries stay next to the exe and are never unpacked to the temp folder.
- Web pages and files open through Explorer, with the normal rights of the user.
- The release workflow builds without write access to the repository. A second job publishes the result and signs its provenance.

## Known limit

Started from an ordinary folder such as Downloads, `FlipGuard.exe` and its two libraries can be changed by any program of the same user before you agree to the UAC prompt. That is true for every portable program. Use **Start with Windows**, and the copy in `Program Files` runs instead.
