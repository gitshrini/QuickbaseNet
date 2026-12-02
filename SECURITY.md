# Security policy

## Reporting a vulnerability

Please do not open a public issue. Use [private vulnerability reporting](https://github.com/sbhogavalli/QuickbaseNet/security/advisories/new) on this repository instead.

Include the version, what you found and how to reproduce it. You should get a reply within a week. Fixes ship as a patch release with a GitHub security advisory.

## Supported versions

Only the latest minor release gets security fixes.

## Tokens

Never paste a Quickbase user token into an issue, a pull request or a log you share. If you did, revoke it in Quickbase under My Preferences > Manage user tokens. The library never logs tokens and `QuickbaseToken.ToString()` returns only the token type.
