# Reference vectors

The expected values in this folder never come from FastData. They were printed by the upstream programs and models listed below, which are
not part of this repository.

| File | Content |
| --- | --- |
| `Structures.txt` | PGM, RRR, Elias-Fano, Hyble, ConstMap, Bloom filter and hash vectors |
| `GPerf.txt` | What gperf computes for its own test keywords and for constructed ones |

## Sources

| Component | Kind | Source and revision |
| --- | --- | --- |
| gperf | upstream output | GNU gperf 505cdb45 (GPL-3.0) |
| PGM | upstream output | gvinciguerra/PGM-index c6fcf3d3 (Apache-2.0) |
| RRR | upstream output | vgteam/sdsl-lite 1dfe701f (GPL-3.0) |
| Elias-Fano | upstream output | ot/succinct 669eebbd (Apache-2.0) |
| Hyble | upstream output | purplesyringa/h e6c2892b (Apache-2.0 or MIT) |
| ConstMap | upstream output, partly | lemire/constmap ec81b662 (Apache-2.0) |
| xxHash64 | upstream output | Cyan4973/xxHash 2ec67cae (BSD-2-Clause) |
| MurmurHash3 finalizer | upstream output | aappleby/smhasher 07bb4de1 (public domain) |
| SplitMix64 finalizer | model, checked against a published sequence | apache/commons-rng 816f86a8 |
| Default, DJB2 and whole-input string hashes | independent model | - |
| Bloom filter | independent model | `Docs/Architecture/DataStructures.md` |

Only the output of the upstream programs is stored, never their source.

## Where FastData and upstream differ

- **ConstMap** stores different cells. FastData removes the two other edges of a peeled key in ascending order, while upstream removes them in descending order
  when the middle edge was peeled. Seed, segment geometry and slots must be equal, and the slots upstream reads for a key must combine to its index. FastData
  also counts attempts from one rather than zero, which moves the attempts that resize the segments. The upstream copy was patched to that start,
  which changes nothing when the first seed succeeds.
- **RRR** numbers the masks of a class in ascending order, sdsl-lite in the ascending order of the reversed masks. Every block was reversed for upstream, after
  which classes, pointers and offsets are equal. The tests turn off raw mask storage, which sdsl-lite does not have.
- **Elias-Fano** samples every 128th zero, starting with position 0. The other samples are compared with succinct's `select0`.
- **PGM** uses all processors from 32,768 keys, so its segments then depend on the machine. No vector has that many keys. Floating-point keys are compared
  through their ordered integer coordinates, which upstream indexes as `uint64_t`.
  FastData also ends a segment after 2^22 ranks, which no vector reaches.
- **Hyble** hashes with `hash * seed`. Upstream takes both as parameters and was given the same ones.
- **xxHash64** has no seed parameter in FastData, so there are only vectors for seed zero.

## Line formats

Lists are separated by commas, and words are hexadecimal. `VectorFile.Keys` expands these key tokens, with arithmetic that wraps at 64 bits:

- `123`: one key
- `+d*n`: n more keys, each d above the previous one
- `~s*n*m`: n more keys with pseudo-random gaps from 1 to m, where s seeds a 64-bit LCG
- `#s*n`: n outputs of SplitMix64 started at state s

The lines are:

- `pgm type epsilon epsilon-recursive keys level-offsets key:slope-bits:intercept query:position`
- `rrr keys superblock:classes:pointer offsets`, without empty superblocks
- `ef keys lower-bit-count upper-bits lower-bits samples`
- `hyble keys seed approx-range capacity displacements positions-hash`, with FNV-1a over the 64-bit positions, or `none` if all 256 seeds fail
- `constmap keys seed segment-length segment-count-length cells slot:slot:slot` with the slots of the first 40 keys, or `none` for duplicate hashes
- `bloom hashes words`
- `xxh64 length hash folded-hash` and `whole length hash folded-hash`, over the buffer of xxHash's `sanity_test.c`
- `djb2 encoding input default avalanche folded-default folded-avalanche`
- `fmix64 value hash` and `mix64 value hash`
- `gperf options keywords positions increments association-values smallest-hash largest-hash`: percent-encoded keywords, 0-based positions with -1 for the last
  byte, `position:+increment`, `value*count` runs. Positions are `given` with `-k`, and the line ends with `none` if gperf finds no function.
