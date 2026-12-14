# Changelog

All notable changes to Metano are documented here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the project
adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## 5.1.1

_2026-12-14_


### 🐛 Bug Fixes

* bind a module-declared name an inlined initializer reads under its alias ([#905](https://github.com/danfma/metano/issues/905)) ([80ef6a9](https://github.com/danfma/metano/commit/80ef6a9cca3c5dc8549a98edd61b2d3b256e1ea2)), closes [#795](https://github.com/danfma/metano/issues/795) [#811](https://github.com/danfma/metano/issues/811)
* compare string enums by their underlying values in relational patterns ([#890](https://github.com/danfma/metano/issues/890)) ([a238b8d](https://github.com/danfma/metano/commit/a238b8d0b24411556a46e2550c167648ebb3073e)), closes [#876](https://github.com/danfma/metano/issues/876)
* declare $default with the outer type parameters of a nested struct ([#913](https://github.com/danfma/metano/issues/913)) ([c27909a](https://github.com/danfma/metano/commit/c27909aca5ca6dcf718be68f12818473b2ab00aa)), closes [#911](https://github.com/danfma/metano/issues/911)
* export the static fields and properties of extension hosts as module variables ([#893](https://github.com/danfma/metano/issues/893)) ([ae864e3](https://github.com/danfma/metano/commit/ae864e335f795ba3384918bcfdcfd6f7e52981da)), closes [#896](https://github.com/danfma/metano/issues/896) [#897](https://github.com/danfma/metano/issues/897) [#859](https://github.com/danfma/metano/issues/859)
* give a generic struct's default the type argument's default for its type-parameter fields ([#894](https://github.com/danfma/metano/issues/894)) ([2faf335](https://github.com/danfma/metano/commit/2faf33554bdaad51d95a1e139b9a79db0c50afb7)), closes [#851](https://github.com/danfma/metano/issues/851)
* keep null! on a store to a nullable destination used as non-null ([#904](https://github.com/danfma/metano/issues/904)) ([244db5f](https://github.com/danfma/metano/commit/244db5ffa9d1082d34239193701ae7cbe75cfb0e)), closes [#814](https://github.com/danfma/metano/issues/814)
* lower string.Concat to the string.Join mapping ([#881](https://github.com/danfma/metano/issues/881)) ([be9fa31](https://github.com/danfma/metano/commit/be9fa31ceb544b54bbeeb117b4272cf705006250)), closes [#879](https://github.com/danfma/metano/issues/879)
* map EqualityComparer<T> and Comparer<T> to the runtime comparer interfaces in type positions ([#895](https://github.com/danfma/metano/issues/895)) ([5f6a1f6](https://github.com/danfma/metano/commit/5f6a1f61789344d52d4bfe94c8057e390e20cc72)), closes [#899](https://github.com/danfma/metano/issues/899) [#900](https://github.com/danfma/metano/issues/900) [#901](https://github.com/danfma/metano/issues/901) [#845](https://github.com/danfma/metano/issues/845)
* resolve typeof(T) in instance property accessors of reified generic classes ([#891](https://github.com/danfma/metano/issues/891)) ([ca3cf90](https://github.com/danfma/metano/commit/ca3cf9014ef9c2e335908bec40c7272dad3b7efe)), closes [#722](https://github.com/danfma/metano/issues/722) [#860](https://github.com/danfma/metano/issues/860)
* scan nested types and extension blocks for runtime questions ([#916](https://github.com/danfma/metano/issues/916)) ([55879ab](https://github.com/danfma/metano/commit/55879ab1566b07039af89a2f7ca3ed680b5d2b86)), closes [#914](https://github.com/danfma/metano/issues/914)
* specialize nested types over their containers' type arguments ([#923](https://github.com/danfma/metano/issues/923)) ([42ea90d](https://github.com/danfma/metano/commit/42ea90ddf558e2986f9e481877abce1bdfb47f2e)), closes [#915](https://github.com/danfma/metano/issues/915)

## 5.1.0

_2026-12-10_


### ✨ Features

* target .NET 11 in the Metano packages alongside .NET 10 ([#872](https://github.com/danfma/metano/issues/872)) ([5d1c87a](https://github.com/danfma/metano/commit/5d1c87a61d9bdc1837ef420d6b50e54c8124cfb8))

### 🐛 Bug Fixes

* compare decimal patterns by value ([#875](https://github.com/danfma/metano/issues/875)) ([8924405](https://github.com/danfma/metano/commit/892440515f1acc9fe3e71eb713530e39dfee8d48))
* **runtime:** drop the unused import that breaks source-condition consumers ([#871](https://github.com/danfma/metano/issues/871)) ([df84f59](https://github.com/danfma/metano/commit/df84f59524d8867a5b640fd4cfb087f725dbd038))

## 5.0.0

_2026-12-03_


### ⚠ BREAKING CHANGES

* class/notnull constraints emit `T extends {}`; a `new` hide of a reserved virtual is renamed (e.g. resetDefault); a static class whose extension members are all ignored emits as a class; unsafe override/interface shapes are MS0001 errors; MSBuild auto-forwards only Configuration (use MetanoForwardedProperties); STJ-tagged closed families use the STJ discriminant name and tags; DateTimeOffset.UtcNow uses the UTC zone. See the consumer guide's "Migrating to 5.0" section.

### ✨ Features

* ship the wave 16 fixes and STJ-aligned closed-family discriminants ([e9d0c86](https://github.com/danfma/metano/commit/e9d0c860996575c61b0f120d5c9d6aefe9faa97a)), closes [#782](https://github.com/danfma/metano/issues/782) [#838](https://github.com/danfma/metano/issues/838) [#840](https://github.com/danfma/metano/issues/840) [#841](https://github.com/danfma/metano/issues/841) [#842](https://github.com/danfma/metano/issues/842) [#849](https://github.com/danfma/metano/issues/849) [#856](https://github.com/danfma/metano/issues/856) [#857](https://github.com/danfma/metano/issues/857) [#858](https://github.com/danfma/metano/issues/858) [#861](https://github.com/danfma/metano/issues/861) [#862](https://github.com/danfma/metano/issues/862) [#863](https://github.com/danfma/metano/issues/863) [#864](https://github.com/danfma/metano/issues/864) [#865](https://github.com/danfma/metano/issues/865) [#866](https://github.com/danfma/metano/issues/866)

## 4.1.0

_2026-11-27_


### ✨ Features

* lower custom interpolated string handlers, self-type CRTP library statics, spread params in normal form ([#854](https://github.com/danfma/metano/issues/854)) ([fd0584f](https://github.com/danfma/metano/commit/fd0584ffec0ae51f9aa4425e4f054cc68bb2f434)), closes [#828](https://github.com/danfma/metano/issues/828) [#835](https://github.com/danfma/metano/issues/835) [#832](https://github.com/danfma/metano/issues/832) [#834](https://github.com/danfma/metano/issues/834) [#836](https://github.com/danfma/metano/issues/836) [#829](https://github.com/danfma/metano/issues/829) [#828](https://github.com/danfma/metano/issues/828) [#829](https://github.com/danfma/metano/issues/829) [#832](https://github.com/danfma/metano/issues/832) [#834](https://github.com/danfma/metano/issues/834) [#835](https://github.com/danfma/metano/issues/835) [#836](https://github.com/danfma/metano/issues/836)

## 4.0.3

_2026-11-27_


### 🐛 Bug Fixes

* treat nested and referenced [External] types as ambient, type-check private-ctor descriptors, publish property and event claims ([#833](https://github.com/danfma/metano/issues/833)) ([35b406a](https://github.com/danfma/metano/commit/35b406a6031fd6e49ad23004d77990d323981aa2)), closes [#826](https://github.com/danfma/metano/issues/826) [#827](https://github.com/danfma/metano/issues/827) [#822](https://github.com/danfma/metano/issues/822) [#822](https://github.com/danfma/metano/issues/822) [#826](https://github.com/danfma/metano/issues/826) [#827](https://github.com/danfma/metano/issues/827)

## 4.0.2

_2026-11-26_


### ⚡ Performance

* lower expression temporaries without immediately invoked functions ([#824](https://github.com/danfma/metano/issues/824)) ([e1d3739](https://github.com/danfma/metano/commit/e1d373994bb355a8c1e42cef8816a633d6cfe439)), closes [#804](https://github.com/danfma/metano/issues/804)

## 4.0.1

_2026-11-26_


### 🐛 Bug Fixes

* keep inherited claiming members internal and publish the claim on the implementing class ([#823](https://github.com/danfma/metano/issues/823)) ([8209cc6](https://github.com/danfma/metano/commit/8209cc60882f5380012f3117c0ef53813865eb0c)), closes [#819](https://github.com/danfma/metano/issues/819) [#822](https://github.com/danfma/metano/issues/822) [#821](https://github.com/danfma/metano/issues/821)

## 4.0.0

_2026-11-26_


### ⚠ BREAKING CHANGES

* consumers of the generated code and of metano-runtime need
"ESNext.Disposable" in their tsconfig `lib`. Below target ESNext,
`importHelpers` with `tslib` (^2.6.0) is strongly recommended, and generated
packages that use `using` declare tslib as an optional peer dependency.
Hand-written TypeScript implementers of the runtime `IDisposable` must add
`[Symbol.dispose]()`. Libraries generated with 3.x must be regenerated before
their IDisposable instances are used through an interface or type parameter in
a native `using`. The `tryFinally` opt-out restores the 3.3.0 lowering of
`using` only; the alias and the `lib` requirement stay.

### ✨ Features

* emit native using declarations and track build inputs (wave 11) ([#820](https://github.com/danfma/metano/issues/820)) ([9967164](https://github.com/danfma/metano/commit/9967164fc7dd7ca0300ff7a657e9f10600e6800e)), closes [#817](https://github.com/danfma/metano/issues/817) [#818](https://github.com/danfma/metano/issues/818) [#797](https://github.com/danfma/metano/issues/797) [#819](https://github.com/danfma/metano/issues/819) [#797](https://github.com/danfma/metano/issues/797) [#817](https://github.com/danfma/metano/issues/817) [#818](https://github.com/danfma/metano/issues/818) [#819](https://github.com/danfma/metano/issues/819)

## 3.3.0

_2026-11-26_


### ✨ Features

* ship wave 10 (field declarations, IDisposable, extension indexers, strict-mode output) ([#816](https://github.com/danfma/metano/issues/816)) ([4b97dc7](https://github.com/danfma/metano/commit/4b97dc71fdbc4e34055f27a08460381e7dfef278)), closes [#795](https://github.com/danfma/metano/issues/795) [#523](https://github.com/danfma/metano/issues/523) [#766](https://github.com/danfma/metano/issues/766) [#776](https://github.com/danfma/metano/issues/776) [#787](https://github.com/danfma/metano/issues/787) [#791](https://github.com/danfma/metano/issues/791) [#794](https://github.com/danfma/metano/issues/794) [#795](https://github.com/danfma/metano/issues/795) [#796](https://github.com/danfma/metano/issues/796) [#798](https://github.com/danfma/metano/issues/798) [#799](https://github.com/danfma/metano/issues/799) [#800](https://github.com/danfma/metano/issues/800) [#801](https://github.com/danfma/metano/issues/801) [#802](https://github.com/danfma/metano/issues/802) [#550](https://github.com/danfma/metano/issues/550)

## 3.2.0

_2026-11-25_


### ✨ Features

* ship wave 9 (silent miscompile errors, Metanui defects, build gate, packaging) ([#792](https://github.com/danfma/metano/issues/792)) ([cfa69fb](https://github.com/danfma/metano/commit/cfa69fb81d78024fb11487402c168f54ceec78b3)), closes [#744](https://github.com/danfma/metano/issues/744) [#747](https://github.com/danfma/metano/issues/747) [#749](https://github.com/danfma/metano/issues/749) [#750](https://github.com/danfma/metano/issues/750) [#751](https://github.com/danfma/metano/issues/751) [#752](https://github.com/danfma/metano/issues/752) [#753](https://github.com/danfma/metano/issues/753) [#754](https://github.com/danfma/metano/issues/754) [#755](https://github.com/danfma/metano/issues/755) [#757](https://github.com/danfma/metano/issues/757) [#758](https://github.com/danfma/metano/issues/758) [#759](https://github.com/danfma/metano/issues/759) [#761](https://github.com/danfma/metano/issues/761) [#764](https://github.com/danfma/metano/issues/764) [#765](https://github.com/danfma/metano/issues/765) [#768](https://github.com/danfma/metano/issues/768) [#769](https://github.com/danfma/metano/issues/769) [#770](https://github.com/danfma/metano/issues/770) [#772](https://github.com/danfma/metano/issues/772) [#773](https://github.com/danfma/metano/issues/773) [#774](https://github.com/danfma/metano/issues/774) [#775](https://github.com/danfma/metano/issues/775) [#778](https://github.com/danfma/metano/issues/778) [#779](https://github.com/danfma/metano/issues/779) [#785](https://github.com/danfma/metano/issues/785) [#746](https://github.com/danfma/metano/issues/746) [#748](https://github.com/danfma/metano/issues/748) [#767](https://github.com/danfma/metano/issues/767) [#786](https://github.com/danfma/metano/issues/786)

### 🐛 Bug Fixes

* **release:** stop smoke-test build servers before semantic-release packs ([#793](https://github.com/danfma/metano/issues/793)) ([30aacf5](https://github.com/danfma/metano/commit/30aacf5da15c3cadd3c6779e740bf99cf76747b6))

## 3.1.0

_2026-11-25_


### ✨ Features

* ship wave 7 (closed hierarchies, record value semantics, .js specifiers, read-only JS array views) ([#742](https://github.com/danfma/metano/issues/742)) ([976ba74](https://github.com/danfma/metano/commit/976ba74115197ca4df6a1fe1d0798b4301b8fcfd)), closes [#304](https://github.com/danfma/metano/issues/304) [#695](https://github.com/danfma/metano/issues/695) [#733](https://github.com/danfma/metano/issues/733) [#734](https://github.com/danfma/metano/issues/734) [#735](https://github.com/danfma/metano/issues/735) [#664](https://github.com/danfma/metano/issues/664) [#573](https://github.com/danfma/metano/issues/573) [#737](https://github.com/danfma/metano/issues/737) [#573](https://github.com/danfma/metano/issues/573) [#664](https://github.com/danfma/metano/issues/664) [#733](https://github.com/danfma/metano/issues/733) [#734](https://github.com/danfma/metano/issues/734) [#737](https://github.com/danfma/metano/issues/737) [#304](https://github.com/danfma/metano/issues/304) [#695](https://github.com/danfma/metano/issues/695)
* ship wave 8 (closed-family unions, closure-free switch expressions, [ObjectArgs] records, symbol-based imports) ([#760](https://github.com/danfma/metano/issues/760)) ([de031a8](https://github.com/danfma/metano/commit/de031a81d297a7d4376ac4f1c097124d9616b54e)), closes [#738](https://github.com/danfma/metano/issues/738) [#735](https://github.com/danfma/metano/issues/735) [#743](https://github.com/danfma/metano/issues/743) [#745](https://github.com/danfma/metano/issues/745) [#741](https://github.com/danfma/metano/issues/741) [#740](https://github.com/danfma/metano/issues/740) [#735](https://github.com/danfma/metano/issues/735) [#738](https://github.com/danfma/metano/issues/738) [#739](https://github.com/danfma/metano/issues/739) [#740](https://github.com/danfma/metano/issues/740) [#741](https://github.com/danfma/metano/issues/741) [#743](https://github.com/danfma/metano/issues/743) [#745](https://github.com/danfma/metano/issues/745)

### 📝 Documentation

* document that object maps to Object and object? to Object | null ([#736](https://github.com/danfma/metano/issues/736)) ([30c955e](https://github.com/danfma/metano/commit/30c955e8a171dd9828aab4183c2c81139279252c)), closes [#732](https://github.com/danfma/metano/issues/732)

## 3.0.2

_2026-11-24_


### 🐛 Bug Fixes

* clear the post-3.0 backlog (wave 6) ([#729](https://github.com/danfma/metano/issues/729)) ([187c884](https://github.com/danfma/metano/commit/187c884f37ad92d3e50daa7fcad47ca13c5fc9dd)), closes [#243](https://github.com/danfma/metano/issues/243) [#261](https://github.com/danfma/metano/issues/261) [#288](https://github.com/danfma/metano/issues/288) [#327](https://github.com/danfma/metano/issues/327) [#338](https://github.com/danfma/metano/issues/338) [#340](https://github.com/danfma/metano/issues/340) [#347](https://github.com/danfma/metano/issues/347) [#350](https://github.com/danfma/metano/issues/350) [#353](https://github.com/danfma/metano/issues/353) [#354](https://github.com/danfma/metano/issues/354) [#357](https://github.com/danfma/metano/issues/357) [#359](https://github.com/danfma/metano/issues/359) [#369](https://github.com/danfma/metano/issues/369) [#375](https://github.com/danfma/metano/issues/375) [#376](https://github.com/danfma/metano/issues/376) [#379](https://github.com/danfma/metano/issues/379) [#384](https://github.com/danfma/metano/issues/384) [#387](https://github.com/danfma/metano/issues/387) [#391](https://github.com/danfma/metano/issues/391) [#400](https://github.com/danfma/metano/issues/400) [#401](https://github.com/danfma/metano/issues/401) [#402](https://github.com/danfma/metano/issues/402) [#404](https://github.com/danfma/metano/issues/404) [#405](https://github.com/danfma/metano/issues/405) [#408](https://github.com/danfma/metano/issues/408) [#410](https://github.com/danfma/metano/issues/410) [#422](https://github.com/danfma/metano/issues/422) [#436](https://github.com/danfma/metano/issues/436) [#441](https://github.com/danfma/metano/issues/441) [#442](https://github.com/danfma/metano/issues/442) [#449](https://github.com/danfma/metano/issues/449) [#462](https://github.com/danfma/metano/issues/462) [#464](https://github.com/danfma/metano/issues/464) [#502](https://github.com/danfma/metano/issues/502) [#512](https://github.com/danfma/metano/issues/512) [#521](https://github.com/danfma/metano/issues/521) [#525](https://github.com/danfma/metano/issues/525) [#545](https://github.com/danfma/metano/issues/545) [#547](https://github.com/danfma/metano/issues/547) [#551](https://github.com/danfma/metano/issues/551) [#553](https://github.com/danfma/metano/issues/553) [#554](https://github.com/danfma/metano/issues/554) [#555](https://github.com/danfma/metano/issues/555) [#557](https://github.com/danfma/metano/issues/557) [#561](https://github.com/danfma/metano/issues/561) [#562](https://github.com/danfma/metano/issues/562) [#565](https://github.com/danfma/metano/issues/565) [#572](https://github.com/danfma/metano/issues/572) [#574](https://github.com/danfma/metano/issues/574) [#576](https://github.com/danfma/metano/issues/576) [#577](https://github.com/danfma/metano/issues/577) [#578](https://github.com/danfma/metano/issues/578) [#581](https://github.com/danfma/metano/issues/581) [#584](https://github.com/danfma/metano/issues/584) [#585](https://github.com/danfma/metano/issues/585) [#586](https://github.com/danfma/metano/issues/586) [#587](https://github.com/danfma/metano/issues/587) [#589](https://github.com/danfma/metano/issues/589) [#594](https://github.com/danfma/metano/issues/594) [#595](https://github.com/danfma/metano/issues/595) [#602](https://github.com/danfma/metano/issues/602) [#604](https://github.com/danfma/metano/issues/604) [#605](https://github.com/danfma/metano/issues/605) [#609](https://github.com/danfma/metano/issues/609) [#614](https://github.com/danfma/metano/issues/614) [#617](https://github.com/danfma/metano/issues/617) [#619](https://github.com/danfma/metano/issues/619) [#626](https://github.com/danfma/metano/issues/626) [#635](https://github.com/danfma/metano/issues/635) [#640](https://github.com/danfma/metano/issues/640) [#652](https://github.com/danfma/metano/issues/652) [#663](https://github.com/danfma/metano/issues/663) [#689](https://github.com/danfma/metano/issues/689)

## 3.0.1

_2026-11-23_


### 🐛 Bug Fixes

* import the owner of a nested record case as a value when a pattern tests it ([#727](https://github.com/danfma/metano/issues/727)) ([18541e0](https://github.com/danfma/metano/commit/18541e058ba5fe166a834413e68f3eed9ab703e2)), closes [#726](https://github.com/danfma/metano/issues/726)
* **release:** cap the GitHub release body below the 125k limit ([#728](https://github.com/danfma/metano/issues/728)) ([6b7f713](https://github.com/danfma/metano/commit/6b7f713ba9ead47fde4c293f8506e15b8b2a0bd4))

## 3.0.0

_2026-11-23_


### ⚠ BREAKING CHANGES

* map the 011c collections to the metano-runtime classes (#335)
* emit 64-bit enums as bigint (#701)
* every public plain object of an [EmitPackage] library gets
a guard and a descriptor; strict unions emit a separate .guard.ts module;
MS0005 no longer warns for type-only import cycles.
* UnionGuardRegistry, registerUnionGuard and
getUnionGuard are removed from system/json; a strict union guard lives
in its own generated module (FR-029).
* hand-written TypeScript that merged declarations into
a nested-type namespace, or imported a nested type as a namespace
member value, must use the owner's static getter or the `Owner.Inner`
type alias instead.
* interface tests are nominal (is, patterns, [GenerateGuard]
interfaces and overload dispatchers); casts to interfaces, primitives,
enums and structs are checked; an [EmitPackage] library emits the
descriptor of every public type.
* system/reference-cast is removed; castTo is exported
from system/reflection (and still from the package root).
* hand-written TypeScript that merged declarations into a
companion namespace must use the companion object instead.
* hand-written TypeScript that merged declarations into the
UUID or ImmutableCollection namespaces must use the objects instead.
* a numeric enum is no longer a TS enum; reverse lookups
(`E[0]`) and `enum`-only type positions no longer exist.
* the Metano.Build NuGet package is replaced by
Metano.Build.TypeScript and gets no 3.x version; swap the
PackageReference (property names are unchanged). Settings set in
Directory.Build.targets now apply, a disabled target no longer runs
MetanoPostBuildCommand, and the toolchain key file is renamed
<project>.MetanoToolchain.typescript.cache.
* print consecutive class fields without blank lines (#682)
* run user-defined operators and conversions at their use sites (#599)
* **typescript:** declare user operators as named static helpers (#599)
* wrap int and uint arithmetic in the default context (#639)
* hand AdoptCachedOutput the restored state as one record
* give BCL exceptions their metano-runtime class (#651)
* metano-runtime's isInt64 / isUInt64 now test a bigint over
the whole long / ulong range (they tested a safe-integer number), and
tryParseInt64 returns [found, bigint]; the staging exports isInt64Value,
isUInt64Value and tryParseInt64Value are removed. The hidden
WhenInt64IsBigInt named argument of [MapMethod] / [MapProperty] is removed.
* the TypeScript target emits C# long, ulong, nint and nuint as
native bigint instead of number. Generated signatures, literals (5n),
arithmetic, conversions, JSON descriptors and overload dispatch change for
every source that evaluates in 64 bits; hand-written TypeScript that passes or
reads these values as number must pass bigint (5n, BigInt(n)) and convert with
Number(x). See the 3.0 migration notes in CHANGELOG.md and spec 012.
* emit the fast path at direct method call sites (#25)
* generated method overload fast paths are no longer
private. Each is emitted with its C# overload's visibility (`public`,
`protected`, `internal` as public + `@internal`), so they appear in the
`.d.ts` (`addXY`, `fInt32`, `nowDefault`, ...). Fast paths of overrides
and interface implementations take the root declaration's name: an
interface overload group now declares its fast-path signatures
(`areaS(s: number)`, `areaWH(w, h)`) beside the dispatcher signatures,
so a hand-written class implementing a generated interface must
implement them (TS2420), and an implementer's fast path is named after
the interface's parameters (`Sq.areaSide` becomes `Sq.areaS`). A class
that only overrides overloads of an inherited group emits `override`
fast paths and no dispatcher (it used to emit a dispatcher replacing the
base's); a class adding overloads to an inherited group emits an
`override` dispatcher whose signatures include the base's. A `new`
method or a derived overload whose fast-path name an inherited member
holds takes `$` (`addX$`, MS0067). Abstract overload groups are emitted
(`abstract runX(...)` plus the dispatcher) instead of being skipped with
MS0001. A type implementing one generic interface more than once emits a
runtime dispatcher under each root fast-path name and reports MS0069. A
user member named like an inherited fast path is now an error (MS0068).
* generated TypeScript now constructs every class with two
or more constructors through its factories (`Money.fromCents(1990)`)
and selects base overloads with `super(Money.byMoneyAmount, amount)`,
passing omitted default arguments explicitly. The constructor's fallback
branches only serve hand-written `new T(...)`: hand-written TypeScript
that patches or overrides a generated dispatcher is bypassed by these
calls. JSON TypeSpecs call the `[JsonConstructor]` overload's factory,
and a non-public factory called from a nested type or a TypeSpec is
emitted public.
* every class with two or more constructors gains public
API in its `.d.ts`: protected selector symbols, selector constructor
signatures and static factories named after the constructor parameters
(`fromAmount`, `fromWidthHeight`, `fromDefault`). Renaming a constructor
parameter renames its factory and selector. A derived class inherits
the base factories it does not redeclare, and they return the base type.
A struct with constructor overloads accepts `new S()` again. Fast paths
whose names a factory or a user member claims take a `$` suffix
(`fromAmount$`) and report MS0067; a derived user static named like an
inherited factory fails the build with MS0068.
* generated fast-path and operator-helper names change:
every Int, Long, ULong, Bool and Float spelling becomes the CLR name
(fInt -> fInt32, gLong -> gInt64, wULong -> wUInt64, pickLong/pickULong
-> pickInt64/pickUInt64, sumIntArray -> sumInt32Array, hIntOrNull ->
hInt32OrNull, __addAcctLong/__addAcctULong -> __addAcctInt64/
__addAcctUInt64), identityValue -> identityT, now -> nowDefault, and the
former duplicates split (uInt32/uUInt32, lListOfInt32/lInt32Array,
kNumericsDecimal/kOtherDecimal). Operator fast paths are now public.
* Generated JSON contexts need metano-runtime 3.0.0. On
the wire: byte[] is written as base64 (a number-array payload now
throws); members with a conditional [JsonIgnore] are written and read
(a missing non-nullable one throws "Missing required property");
contexts with JsonSerializerDefaults.Web write camelCase names and read
case-insensitively; existing [JsonDerivedType] registrations now write
and require the tag, and invalid ones fail the build with MS0032; JSON
null for a struct property, element or dictionary value throws
JsonException. Generic root getters use System.Text.Json's JsonTypeInfo
names (ctx.list -> ctx.listEpisodeSummary; set TypeInfoPropertyName to
choose another). See docs/serialization.md "Migrating to 3.0".
* `deserialize` and `deserializeText` through a `TypeSpec`
now return `T | null`. The JSON text `null` used to throw; it now returns
`null`, as `System.Text.Json` does for reference types. Code such as
`const order: Order = JsonSerializer.deserialize(data, ctx.order);` no
longer compiles under `strict`. Handle the null (`if (order === null) …`),
or assert it when the payload can never be `null`
(`JsonSerializer.deserialize(data, ctx.order)!`). `serialize` through a
`TypeSpec` now accepts `null`, returns `null` for it and is typed
`Record<string, unknown> | null`. `BoundSerializer` changes the same way.
Struct contracts (`record struct`) and value-type roots
(`valueType: true`) still throw `JsonException` for `null`. Value roots
(`ValueSpec`) already carry `| null` in their type argument.
* JsonSerializer.serialize returns a JSON.rawJSON leaf
instead of a number for each decimal. JSON.stringify of the tree works
unchanged and now writes every digit, and passing the tree back to
deserialize works. Code that inspects the tree and expects a number sees
a frozen object whose rawJSON property holds the text: read it with
new Decimal(leaf.rawJSON) (exact) or Number(leaf.rawJSON) (rounded), or
register a custom decimal converter.
* the Metano package no longer ships net8.0 and net9.0
assets; projects referencing it must target net10.0 or later.

### ✨ Features

* add enumFromRaw and enumIsDefined and retire the union guard registry ([#335](https://github.com/danfma/metano/issues/335)) ([22f67ef](https://github.com/danfma/metano/commit/22f67ef57bd16976c088ab05d49a0a807932614b))
* add explicit runtime exports with source conditions and a bundler smoke step ([#335](https://github.com/danfma/metano/issues/335)) ([29859e0](https://github.com/danfma/metano/commit/29859e09a530620e571e0fecb72012c9cd2e61db))
* add ImmutableArray siblings and correct the 011h builders ([#335](https://github.com/danfma/metano/issues/335)) ([b00e607](https://github.com/danfma/metano/commit/b00e607a580054759b5232b9c8da36e658042d8d))
* add reference-conversion covariance, LINQ type-argument slots and the JSON runtimeType link ([#335](https://github.com/danfma/metano/issues/335)) ([0fd162d](https://github.com/danfma/metano/commit/0fd162db8ecf2fb394be82c295b261730a64dab9))
* add the asList collections helper ([#335](https://github.com/danfma/metano/issues/335)) ([dec0edd](https://github.com/danfma/metano/commit/dec0edd026f07e7b856a2717fec3d03601692e30))
* add the Boxed runtime value and box-aware type checks ([#335](https://github.com/danfma/metano/issues/335)) ([eec3e6a](https://github.com/danfma/metano/commit/eec3e6a5782906b4c0cb48c0f5a739d70dcf3d92))
* add the int64 IR groundwork and lower checked contexts ([#450](https://github.com/danfma/metano/issues/450)) ([8dd0fa4](https://github.com/danfma/metano/commit/8dd0fa463491693b78bf958399d86bc689419570))
* add the overload-factories scenario to the issue tracker sample ([#25](https://github.com/danfma/metano/issues/25)) ([3cf30bf](https://github.com/danfma/metano/commit/3cf30bf285c3a424917c5e5cc9b79746da7839d2))
* add the runtime type descriptors and checks to system/reflection ([#335](https://github.com/danfma/metano/issues/335)) ([f2519f3](https://github.com/danfma/metano/commit/f2519f3ac6670bc4f09e93b530aecbba5ad05f2a))
* add the runtime-types sample with the Js.Code scenario ([#335](https://github.com/danfma/metano/issues/335)) ([b02ebba](https://github.com/danfma/metano/commit/b02ebba2e8e34bf36fc8ffb05d77d853234d15ae))
* add the toList / toDictionary / toHashSet terminals and drop addEntry / listRemove ([#335](https://github.com/danfma/metano/issues/335)) ([39f8669](https://github.com/danfma/metano/commit/39f8669965e41cc169c2717af548be8279e1bb72))
* add the US3 runtime type scenarios to the runtime-types sample ([#335](https://github.com/danfma/metano/issues/335)) ([5698cfb](https://github.com/danfma/metano/commit/5698cfbab0159382372bfd02027f81e3e642ceb0))
* anchor method fast paths on their root declarations ([#25](https://github.com/danfma/metano/issues/25)) ([3bd5392](https://github.com/danfma/metano/commit/3bd539216acc7af36190fe9dc7a6d4ad15973a5d))
* answer plain-object, generic, array and enum runtime questions ([#335](https://github.com/danfma/metano/issues/335)) ([1425fec](https://github.com/danfma/metano/commit/1425fec782d11ee70b1af5e41028b3c78e168940))
* answer runtime type questions through descriptors ([#335](https://github.com/danfma/metano/issues/335)) ([9a74b5b](https://github.com/danfma/metano/commit/9a74b5bb1e4c982e723a536257460a139ceb1467))
* box enums at C# boxing conversions ([#335](https://github.com/danfma/metano/issues/335)) ([4639593](https://github.com/danfma/metano/commit/4639593b15db3263f79fc0d2271e24b4a397b0c6))
* call overload factories and selectors from generated constructor calls ([#25](https://github.com/danfma/metano/issues/25)) ([9f2301a](https://github.com/danfma/metano/commit/9f2301acfaac21b5f5a61386b764d8487cc80627))
* classify nint and nuint as 64-bit integers in the JSON generator ([#529](https://github.com/danfma/metano/issues/529)) ([6444f8d](https://github.com/danfma/metano/commit/6444f8d00841d3f0ad36599bf029c6b02b6ab511))
* **compiler:** implement reified type parameters for methods, overloads, and calls ([#335](https://github.com/danfma/metano/issues/335)) ([ee49d19](https://github.com/danfma/metano/commit/ee49d192c4ae19168f36df3dabcc889c1bd842b1))
* convert BigInteger through the numeric conversion table in BigInt mode ([#450](https://github.com/danfma/metano/issues/450)) ([f01819b](https://github.com/danfma/metano/commit/f01819b561a3e184baa23f287c634cef013d3d58))
* convert integers read as decimal and call the Decimal methods on decimal stores ([#599](https://github.com/danfma/metano/issues/599)) ([5dd89ff](https://github.com/danfma/metano/commit/5dd89ff4a7d92658a55a869e428aad137a798390)), closes [#662](https://github.com/danfma/metano/issues/662) [#476](https://github.com/danfma/metano/issues/476)
* dispatch and hash 64-bit integers by value in BigInt mode ([#450](https://github.com/danfma/metano/issues/450)) ([01da527](https://github.com/danfma/metano/commit/01da527d8d32095ddb3388b8eb20a32afe6673dc))
* drop the InternalsVisibleTo widening for the TypeScript target ([c206c6b](https://github.com/danfma/metano/commit/c206c6b2b2b2ef7d7771bb2148a038f6f3be5a57)), closes [#25](https://github.com/danfma/metano/issues/25)
* emit 64-bit enums as bigint ([#701](https://github.com/danfma/metano/issues/701)) ([925d0fb](https://github.com/danfma/metano/commit/925d0fb431ec62a9d4b9b2ab375271f448aa001d))
* emit branded companions as pure object literals ([#335](https://github.com/danfma/metano/issues/335)) ([c5e4182](https://github.com/danfma/metano/commit/c5e41824e467d17bac0d59cf50b6d921897be913))
* emit constructor access modifiers in TypeScript ([#432](https://github.com/danfma/metano/issues/432)) ([d4825ef](https://github.com/danfma/metano/commit/d4825ef4447fe683cd6382f18b25c0e01c9b29cf))
* emit numeric enums as const objects with a union or flags alias ([#335](https://github.com/danfma/metano/issues/335)) ([cc6772a](https://github.com/danfma/metano/commit/cc6772a5d8e28bc36290af6e73a43197d0b7e973))
* emit overload factories and type-qualified selector symbols ([#25](https://github.com/danfma/metano/issues/25)) ([13e6ae6](https://github.com/danfma/metano/commit/13e6ae676e33ac71e448b93d3e3204c4742d93d3)), closes [#445](https://github.com/danfma/metano/issues/445)
* emit polymorphic JSON specs for class hierarchies ([#268](https://github.com/danfma/metano/issues/268)) ([c1757b0](https://github.com/danfma/metano/commit/c1757b064b4b9dfbf9d8cc74be4c662dcfecc566))
* emit the fast path at direct method call sites ([#25](https://github.com/danfma/metano/issues/25)) ([12530c4](https://github.com/danfma/metano/commit/12530c4ef28603ef733650cb1d09ec1155721fca))
* format, parse, convert and compare 64-bit integers in BigInt mode ([#450](https://github.com/danfma/metano/issues/450)) ([e971a19](https://github.com/danfma/metano/commit/e971a198565a5e452cd44482e084b95a4b58606b))
* give BCL exceptions their metano-runtime class ([#651](https://github.com/danfma/metano/issues/651)) ([44e13cf](https://github.com/danfma/metano/commit/44e13cfe6768ea4c466e9ad8688b1e55766f89dc)), closes [#628](https://github.com/danfma/metano/issues/628)
* give the runtime exception classes a lazy $runtimeType literal ([#335](https://github.com/danfma/metano/issues/335)) ([cac5db7](https://github.com/danfma/metano/commit/cac5db788f0d78a1392457876f8a2f4b35375e5e)), closes [#651](https://github.com/danfma/metano/issues/651)
* hoist nested types out of their companion namespace ([#335](https://github.com/danfma/metano/issues/335)) ([9fe66ff](https://github.com/danfma/metano/commit/9fe66fff8a4f95bbcfccc1daa181fdccca8dce0f)), closes [#412](https://github.com/danfma/metano/issues/412)
* honor JSON context read options like System.Text.Json ([#268](https://github.com/danfma/metano/issues/268)) ([fa98c0e](https://github.com/danfma/metano/commit/fa98c0efce3cc11c3a534eac5da964a34ed3db47))
* index, size, aggregate and time 64-bit integers in BigInt mode ([#450](https://github.com/danfma/metano/issues/450)) ([9cf76c4](https://github.com/danfma/metano/commit/9cf76c445d0664e2df0abc5545a4afe871a42215))
* lower 64-bit division, remainder and shifts in BigInt mode ([#450](https://github.com/danfma/metano/issues/450)) ([0a7c148](https://github.com/danfma/metano/commit/0a7c1482b345c9eb7ada9b87b4c02269af0a0003))
* lower a list-interface cast from object to asList ([#335](https://github.com/danfma/metano/issues/335)) ([2989ebd](https://github.com/danfma/metano/commit/2989ebd2db92ae305a074b495f9e5db4f5e4e47a))
* lower dynamic operations without the runtime binder ([#335](https://github.com/danfma/metano/issues/335)) ([0cca081](https://github.com/danfma/metano/commit/0cca081bbddc31056dd10c2ae6e7d0d848569ce5))
* lower Js.Code inline TypeScript and the UnsafeCast / AsDynamic escape hatches ([#335](https://github.com/danfma/metano/issues/335)) ([396fa64](https://github.com/danfma/metano/commit/396fa6476be3e0666dcc28a51608dcf3b3a0e971))
* lower member access on AsDynamic() results and warn with MS0057 ([#335](https://github.com/danfma/metano/issues/335)) ([f00c0f0](https://github.com/danfma/metano/commit/f00c0f0774aba498beac279b0af0c68022d9acb4))
* lower narrowing conversions and checked arithmetic of 32-bit integers ([#639](https://github.com/danfma/metano/issues/639)) ([2aeaea2](https://github.com/danfma/metano/commit/2aeaea2b295636e79574e8f785ffa70fa138c3fc))
* make bigint the only 64-bit representation of the TypeScript target ([#450](https://github.com/danfma/metano/issues/450)) ([04485d2](https://github.com/danfma/metano/commit/04485d24851551b490c5b1bc9d34fb3b21756406))
* map long and ulong to bigint in the staging BigInt mode ([#450](https://github.com/danfma/metano/issues/450)) ([08b8854](https://github.com/danfma/metano/commit/08b8854830fe831e12390c07d2bff7dcacae6ec8))
* map the 011c collections to IrCollectionTypeRef in the core ([#335](https://github.com/danfma/metano/issues/335)) ([0c1cd43](https://github.com/danfma/metano/commit/0c1cd43bc95c8f747d32f4cea36ff4933c4d2383))
* map the 011c collections to the metano-runtime classes ([#335](https://github.com/danfma/metano/issues/335)) ([6b1b65c](https://github.com/danfma/metano/commit/6b1b65cf390e8a726f98d869c3d2a86f7462f534))
* map the 64-bit Math and INumber statics in BigInt mode ([#450](https://github.com/danfma/metano/issues/450)) ([e767b48](https://github.com/danfma/metano/commit/e767b4873ed8c85afb5583b2dc354fe04208c1e1))
* map the read-only, immutable, sorted and concurrent collections to the runtime classes ([#335](https://github.com/danfma/metano/issues/335)) ([49cbd15](https://github.com/danfma/metano/commit/49cbd159dc52b5f9c42c15dcff3a7b23bf9c8b6c))
* mirror JsonIgnoreCondition.WhenWritingNull in the generated JSON context ([#667](https://github.com/danfma/metano/issues/667)) ([dc25fb9](https://github.com/danfma/metano/commit/dc25fb9914413342d6926a83f094673fb1722336))
* mirror or diagnose every JSON context option ([#268](https://github.com/danfma/metano/issues/268)) ([e1ddb6f](https://github.com/danfma/metano/commit/e1ddb6f6eeecf80247b5764aae8aead01f56c5fd))
* name Dart overloads with named constructors and fast paths ([#25](https://github.com/danfma/metano/issues/25)) ([a1a7044](https://github.com/danfma/metano/commit/a1a7044b6aaed886dd404666ed56143c64bb6779)), closes [#549](https://github.com/danfma/metano/issues/549)
* name module-function overloads in the IR (spec 013 FR-032) ([dd74caf](https://github.com/danfma/metano/commit/dd74caf8f2bd13db73eac09b907ebce51ce89ded)), closes [#25](https://github.com/danfma/metano/issues/25)
* name overloads by parameter names, then CLR types, then namespaces ([#25](https://github.com/danfma/metano/issues/25)) ([dc92551](https://github.com/danfma/metano/commit/dc9255116e6926c63a86453dcb79d15f9915f705))
* name value types in JSON null errors and reject null struct members ([#268](https://github.com/danfma/metano/issues/268)) ([76dd53c](https://github.com/danfma/metano/commit/76dd53c4815a0fdf0c56f30c6d3b4ce7757e33f8))
* normalize a caught value with toException and run catch filters through tryFilter ([#651](https://github.com/danfma/metano/issues/651)) ([cf0925f](https://github.com/danfma/metano/commit/cf0925fb10fe3f1f56984a46a46e55d2e7cb7cf1))
* pick LINQ aggregates by element type and lower set operators and the static form to the pipe ([#657](https://github.com/danfma/metano/issues/657)) ([ff844b8](https://github.com/danfma/metano/commit/ff844b8be8dda418eead10262ab0686fc1811628))
* pin an overload's suffix with [Name] ([#25](https://github.com/danfma/metano/issues/25)) ([15cca9d](https://github.com/danfma/metano/commit/15cca9df2d5d0a88c4082e3b7f85e8a7bab21246))
* polymorphic JSON for interface and PlainObject hierarchies ([#268](https://github.com/danfma/metano/issues/268)) ([6d477bd](https://github.com/danfma/metano/commit/6d477bd88d5554fbe5d75504150f3495cfe40059))
* pure-annotate the static state initializers ([#335](https://github.com/danfma/metano/issues/335)) ([f4bcfdf](https://github.com/danfma/metano/commit/f4bcfdf25f1d5cd5456ddeb7ed24f78c6d7c4a09)), closes [#361](https://github.com/danfma/metano/issues/361)
* read 64-bit JSON values from their exact text token ([#450](https://github.com/danfma/metano/issues/450)) ([a3110fe](https://github.com/danfma/metano/commit/a3110fe7fd9528f4078508f7a5548078e1f19e8d)), closes [#457](https://github.com/danfma/metano/issues/457)
* read a char as its UTF-16 code unit and escape lone surrogates ([#501](https://github.com/danfma/metano/issues/501)) ([83a9591](https://github.com/danfma/metano/commit/83a959167ad564f6e8b9e272ffcb3c77cc8c41ec))
* read and write 64-bit JSON values as exact bigint trees ([#450](https://github.com/danfma/metano/issues/450)) ([5d9b88e](https://github.com/danfma/metano/commit/5d9b88ea7b32fef11c510db28cbad88d5dba9b5e)), closes [#457](https://github.com/danfma/metano/issues/457)
* read decimal JSON numbers exactly ([#457](https://github.com/danfma/metano/issues/457)) ([9ed53e7](https://github.com/danfma/metano/commit/9ed53e7e3f3f82668ff4875a4241b8c623a6d224))
* reject reading the tag of an abstract JSON registration ([#268](https://github.com/danfma/metano/issues/268)) ([954453c](https://github.com/danfma/metano/commit/954453ccc24772fa32832187190c4dc9d58f4c7f))
* render collection tests through descriptors and pass type arguments ([#335](https://github.com/danfma/metano/issues/335)) ([c42499d](https://github.com/danfma/metano/commit/c42499d27b33e7726d0881184b536dcf1f2a2664))
* report 64-bit interop boundaries in BigInt mode ([#450](https://github.com/danfma/metano/issues/450)) ([d1f029c](https://github.com/danfma/metano/commit/d1f029c55e2a545de2df23a5fc92ea7ab19250ab))
* report ambiguous dispatch of a branded 64-bit overload group ([#541](https://github.com/danfma/metano/issues/541)) ([8a2fa69](https://github.com/danfma/metano/commit/8a2fa694a7d38740d7e93706f21a3745f225fead))
* return T | null from JSON reads where System.Text.Json can ([#268](https://github.com/danfma/metano/issues/268)) ([ca2adff](https://github.com/danfma/metano/commit/ca2adff90e65d0090d92783c3255204d1baa01bf))
* run static constructors lazily at first use ([#681](https://github.com/danfma/metano/issues/681)) ([d825f8f](https://github.com/danfma/metano/commit/d825f8f0f181e027858ee8fb3dd41738f3759bd9))
* run user-defined operators and conversions at their use sites ([#599](https://github.com/danfma/metano/issues/599)) ([525574e](https://github.com/danfma/metano/commit/525574e6731a0d9175a242ef470f71a60a6b9525)), closes [#600](https://github.com/danfma/metano/issues/600)
* **runtime:** add ReadOnlyList and ConcurrentDictionary ([#335](https://github.com/danfma/metano/issues/335)) ([abcda28](https://github.com/danfma/metano/commit/abcda28490af281928315fae6cd3f07a84878815))
* **runtime:** add SortedSet, SortedDictionary and SortedList ([#335](https://github.com/danfma/metano/issues/335)) ([e40c3b4](https://github.com/danfma/metano/commit/e40c3b4e11840779d3284af8536377bc6dc0c34a))
* **runtime:** add the 011c runtime collections ([#335](https://github.com/danfma/metano/issues/335)) ([001b215](https://github.com/danfma/metano/commit/001b215166d0557337fd3da1f27786a2ecb280e1))
* **runtime:** add the 64-bit and float-to-int conversion helpers ([#450](https://github.com/danfma/metano/issues/450)) ([5c0594a](https://github.com/danfma/metano/commit/5c0594a3fac887e9718e6589f3e5a786221eb368))
* **runtime:** add the immutable collections and their builders ([#335](https://github.com/danfma/metano/issues/335)) ([63cff06](https://github.com/danfma/metano/commit/63cff06de1540d720dd9ed752973b45116c0891a))
* **runtime:** add the invariant-culture standard numeric formatters ([#323](https://github.com/danfma/metano/issues/323)) ([09265ed](https://github.com/danfma/metano/commit/09265edce35848c9118b6dc5ca714a6d69aa0bd0))
* **runtime:** add the red-black tree and sorted-array search cores ([#335](https://github.com/danfma/metano/issues/335)) ([dfa8070](https://github.com/danfma/metano/commit/dfa807069ed39d1b7d9df742071f7b3b7dcaa4eb))
* **runtime:** close collection descriptors through the class literal ([#335](https://github.com/danfma/metano/issues/335)) ([4d3559d](https://github.com/danfma/metano/commit/4d3559df31d444276bc7f4a158bf29cb41863cb8))
* **runtime:** implement 011d reified type helpers and [#711](https://github.com/danfma/metano/issues/711) fixes ([#335](https://github.com/danfma/metano/issues/335)) ([b64f727](https://github.com/danfma/metano/commit/b64f7276d1b077ae8ae946377bb4c071b446e39c))
* **runtime:** publish checked and unchecked dists behind a condition ([#335](https://github.com/danfma/metano/issues/335)) ([902ca90](https://github.com/danfma/metano/commit/902ca9002a605c34e969e45e90da9437ef396bed))
* split Metano.Build into the Metano.Build.TypeScript package ([#328](https://github.com/danfma/metano/issues/328)) ([c269ead](https://github.com/danfma/metano/commit/c269ead2e83ab0a9b443044eb92bf1b4a83bb49c))
* target .NET 10 only and roll the CLI tools forward ([a4b03cd](https://github.com/danfma/metano/commit/a4b03cd298307335f3414eb17ae95ca8fff6db53))
* **ts:** add scope-aware TypeParameterTsResolver and class slot helpers ([#335](https://github.com/danfma/metano/issues/335)) ([298ad65](https://github.com/danfma/metano/commit/298ad6542df79a2f5c4f9cd7ddc0401763fda1e4))
* **ts:** wire reified generic class slots, TypeParameterTsResolver, and [#711](https://github.com/danfma/metano/issues/711) fixes ([#335](https://github.com/danfma/metano/issues/335)) ([293d0a7](https://github.com/danfma/metano/commit/293d0a71059ac12215418d1411a000cccfb94587))
* **typescript:** declare user operators as named static helpers ([#599](https://github.com/danfma/metano/issues/599)) ([449ac08](https://github.com/danfma/metano/commit/449ac089cdb8916bae3f51c7662f5bd4f8b02f5b)), closes [#600](https://github.com/danfma/metano/issues/600)
* wrap and check 64-bit integer overflow in BigInt mode ([#450](https://github.com/danfma/metano/issues/450)) ([72bd83b](https://github.com/danfma/metano/commit/72bd83b65bc49076a12ab31db26f744ea6063f2c))
* wrap int and uint arithmetic in the default context ([#639](https://github.com/danfma/metano/issues/639)) ([58fd778](https://github.com/danfma/metano/commit/58fd778632dc39efaf52e55c5bcf42c7479c934f))
* write decimal JSON numbers with their exact digits ([#458](https://github.com/danfma/metano/issues/458)) ([e79a114](https://github.com/danfma/metano/commit/e79a114b79b2970e5f4125b64515b9f8b1158e98)), closes [#450](https://github.com/danfma/metano/issues/450)

### 🐛 Bug Fixes

* accept a box or a raw value in enum tests and unbox composite patterns ([#335](https://github.com/danfma/metano/issues/335)) ([5197af6](https://github.com/danfma/metano/commit/5197af6f850c9431569516e3e4fda822d3032546))
* accept an optional default on the OrDefault terminals and decide the miss value once ([#601](https://github.com/danfma/metano/issues/601)) ([8cbfbd6](https://github.com/danfma/metano/commit/8cbfbd655ed8963b2bbcd16bcfebf8e9a4b9a076))
* accept JSON numbers at the decimal range limit ([#268](https://github.com/danfma/metano/issues/268)) ([8636c5f](https://github.com/danfma/metano/commit/8636c5f19629ccd33bfb783449d0c78e1a1da749))
* add the missing Analysis using to the descriptor builder ([#506](https://github.com/danfma/metano/issues/506)) ([2d502af](https://github.com/danfma/metano/commit/2d502afc29fdc4b70c50d1c7e2a00df70e1b3274))
* admit a record to the equality guards only if its fields compare by value all the way down ([#651](https://github.com/danfma/metano/issues/651)) ([54ef11e](https://github.com/danfma/metano/commit/54ef11ea0cd5217dbaf375c5509c6e391ccbb683))
* admit to the equality guards only records whose field-wise equality is visible and exact ([#651](https://github.com/danfma/metano/issues/651)) ([6e3f949](https://github.com/danfma/metano/commit/6e3f94988c5e3c4fe0c814adb32fdca3b89b17ce))
* alias runtime helper imports that collide with user names ([#484](https://github.com/danfma/metano/issues/484)) ([fbe2327](https://github.com/danfma/metano/commit/fbe232701477a67cbd5b16a89d194c2d17c964f6))
* align default text lowering and descriptor reachability ([#694](https://github.com/danfma/metano/issues/694)) ([38e1082](https://github.com/danfma/metano/commit/38e10826da270aae049b3698ecf42d23e7cc86b5))
* anchor the branded ambiguity warning at the branded member and tidy its tests ([#541](https://github.com/danfma/metano/issues/541)) ([ef328e6](https://github.com/danfma/metano/commit/ef328e6dadcb56ddf2a9d504cdedda7cfaf9b57f))
* apply review notes to constructor access modifiers ([#432](https://github.com/danfma/metano/issues/432)) ([517ec97](https://github.com/danfma/metano/commit/517ec9723448977d38783dec3c436541d285087a)), closes [#435](https://github.com/danfma/metano/issues/435) [#435](https://github.com/danfma/metano/issues/435)
* apply review notes to the polymorphic JSON generator ([#268](https://github.com/danfma/metano/issues/268)) ([535cda6](https://github.com/danfma/metano/commit/535cda6c7165a67af36bb98fdaee5add7ded53a9))
* apply review notes to Web-defaults JSON naming ([#268](https://github.com/danfma/metano/issues/268)) ([0b2e5b2](https://github.com/danfma/metano/commit/0b2e5b22d241e07079a16c68b6f3c2453db5ce1f))
* apply the [#538](https://github.com/danfma/metano/issues/538) review notes to collection expressions ([#538](https://github.com/danfma/metano/issues/538)) ([dff84e6](https://github.com/danfma/metano/commit/dff84e699925c2c04b787d24cf1a0a31044263d6))
* apply the 012g review notes ([#450](https://github.com/danfma/metano/issues/450)) ([55047b8](https://github.com/danfma/metano/commit/55047b8fd4d3f280d845dbcd338e7b878e335adf))
* apply the 013d re-review notes ([#25](https://github.com/danfma/metano/issues/25)) ([5641e90](https://github.com/danfma/metano/commit/5641e90a44cdb0653466cd62cceebbb57b687c50))
* apply the 013d review notes ([#25](https://github.com/danfma/metano/issues/25)) ([acc7450](https://github.com/danfma/metano/commit/acc7450f29f0537515f75b4fbd39a662cb6ec6b2))
* apply Web-defaults JSON naming like System.Text.Json ([#268](https://github.com/danfma/metano/issues/268)) ([0b57994](https://github.com/danfma/metano/commit/0b57994d333d6be85e666c23b06ab7813918bacd))
* assert a reference cast whose class import closes an import cycle ([#669](https://github.com/danfma/metano/issues/669)) ([f3a09a4](https://github.com/danfma/metano/commit/f3a09a4ff7a34bbc299bb5f0ecb94c20ec0244a0))
* assert lifted, zero-converted and extension-property enum values ([#335](https://github.com/danfma/metano/issues/335)) ([95cadbf](https://github.com/danfma/metano/commit/95cadbf75a1d1d079bf7a2a9243ce5f62eed53bc))
* await a Dart binding whose body awaits and correct the shift-count text ([#639](https://github.com/danfma/metano/issues/639)) ([37c173b](https://github.com/danfma/metano/commit/37c173bb31ca2b4ff2ebca54b902c3cb9153391e)), closes [#549](https://github.com/danfma/metano/issues/549)
* bind a call to a folded replacement to its fast path across packages ([#674](https://github.com/danfma/metano/issues/674)) ([98e6933](https://github.com/danfma/metano/commit/98e69334212ed52aac0d2318c78c4d47d0560665))
* bind BCL exports by origin, never by emitted name ([#477](https://github.com/danfma/metano/issues/477)) ([27c933f](https://github.com/danfma/metano/commit/27c933f34d03d6b650374c04db1797747c91eac5))
* bind calls into ambiguous branded companion groups to the overload C# selected ([#569](https://github.com/danfma/metano/issues/569)) ([8635a57](https://github.com/danfma/metano/commit/8635a5775e8ed426aa3086ad01a900a6ec6a391f))
* bind every C# call into a branded companion group to the overload C# selected ([#569](https://github.com/danfma/metano/issues/569)) ([c10e298](https://github.com/danfma/metano/commit/c10e2986f8a8b157a1597c9752878d67315eaf22)), closes [#599](https://github.com/danfma/metano/issues/599) [#570](https://github.com/danfma/metano/issues/570)
* bind every using alias, declare template receivers with $Type and keep written type arguments ([#675](https://github.com/danfma/metano/issues/675)) ([4e8d579](https://github.com/danfma/metano/commit/4e8d5798126770eb8d208186e6bf512585d72ceb))
* bind only observable out-of-order Dart arguments and keep inline ones typed ([#25](https://github.com/danfma/metano/issues/25)) ([01956ac](https://github.com/danfma/metano/commit/01956acab7d91cf67ac0a18112a2a551be2b334b))
* bind reordered computed-property arguments in source order ([#592](https://github.com/danfma/metano/issues/592)) ([c0c3c69](https://github.com/danfma/metano/commit/c0c3c697927ef0a020620fb6c7d07f940e3c1a8e))
* bind the arguments of a LINQ stage to their parameters ([#632](https://github.com/danfma/metano/issues/632)) ([138fa7b](https://github.com/danfma/metano/commit/138fa7b80caf6f8c005c60d4263370ee750a6f74)), closes [#597](https://github.com/danfma/metano/issues/597)
* bind the decimal instanceof test to the export origin ([#505](https://github.com/danfma/metano/issues/505)) ([230962f](https://github.com/danfma/metano/commit/230962f20ad65159deae18171427f2d513318d1c)), closes [Post-#477](https://github.com/danfma/Post-/issues/477) [#525](https://github.com/danfma/metano/issues/525)
* bind the source form of a user conversion and store with its operand ([#599](https://github.com/danfma/metano/issues/599)) ([86acdf9](https://github.com/danfma/metano/commit/86acdf936552aa7eed63c8c7bff543edb82fe1dd))
* bind the unboxed enum after a constant pattern on a boxed value ([#335](https://github.com/danfma/metano/issues/335)) ([aa70afb](https://github.com/danfma/metano/commit/aa70afb21eb176d6ddb35e11ad48c85d2ab7651b))
* build Decimal values when reading JSON ([#268](https://github.com/danfma/metano/issues/268)) ([a08501e](https://github.com/danfma/metano/commit/a08501eef8dc190f3b94d332f8b7c96cabbecbc3))
* **build:** harden package review follow-ups ([#706](https://github.com/danfma/metano/issues/706)) ([1d9187e](https://github.com/danfma/metano/commit/1d9187e6fb5f111da664449cd47ef4bef7ed56d7))
* **build:** harden TypeScript integration ([#706](https://github.com/danfma/metano/issues/706)) ([d727547](https://github.com/danfma/metano/commit/d727547cf9b597420b95ced70238c0a481db19dc))
* **build:** preserve written package-root search ([#706](https://github.com/danfma/metano/issues/706)) ([487fa76](https://github.com/danfma/metano/commit/487fa76b8154a41e10cbdd024e412c008a10d3be))
* **build:** reap the smoke process group on EPERM and guard stale wrapper pids ([#717](https://github.com/danfma/metano/issues/717)) ([6d2435a](https://github.com/danfma/metano/commit/6d2435a15db18802bb3482e5eb62566ec42b13b5))
* carry protected internal through cross-assembly overrides ([#445](https://github.com/danfma/metano/issues/445)) ([70f6e96](https://github.com/danfma/metano/commit/70f6e960ee33c84ffc4f1f4fe693017d1550dd8c))
* carry the BCL origin on every emitted reference and detect origin clashes ([#477](https://github.com/danfma/metano/issues/477)) ([d085a83](https://github.com/danfma/metano/commit/d085a8386fa526caf6e5ccfa24533a55d52aed7c)), closes [#504](https://github.com/danfma/metano/issues/504)
* cast generic module dispatcher arguments like the class dispatcher ([#25](https://github.com/danfma/metano/issues/25)) ([26fb0d1](https://github.com/danfma/metano/commit/26fb0d1a80e0c8ee2310fc49f4a32a08e42ddce6))
* cast the unwrapped foreach element to the loop variable's type ([#488](https://github.com/danfma/metano/issues/488)) ([f9168a5](https://github.com/danfma/metano/commit/f9168a5d4cf6e650a58d1269b44cb5a954e89ac5))
* check .NET's grammar only for the culture-free decimal.Parse overloads ([#651](https://github.com/danfma/metano/issues/651)) ([d233144](https://github.com/danfma/metano/commit/d233144d18838f998d4a337d809cc559476b35a1))
* check and truncate foreach element conversions like C# ([#450](https://github.com/danfma/metano/issues/450)) ([6f09944](https://github.com/danfma/metano/commit/6f0994478a5b6c0e1266f58b5e5408ffc56ad738))
* check DateTime components in .NET's order ([#651](https://github.com/danfma/metano/issues/651)) ([d7e06b8](https://github.com/danfma/metano/commit/d7e06b8d9e5634b116e6089bc1a1574c96c53cc2))
* claim every module-shaped static class and reserve facade bindings everywhere ([#25](https://github.com/danfma/metano/issues/25)) ([635b32e](https://github.com/danfma/metano/commit/635b32ecfa34b2563ecbf6553062f67cf989a22f)), closes [#549](https://github.com/danfma/metano/issues/549)
* claim module fast paths group by group and build claims from the IR ([#25](https://github.com/danfma/metano/issues/25)) ([6e8ec93](https://github.com/danfma/metano/commit/6e8ec93709e576c687da93f8e15ffda3273e2a65))
* clarify unsupported-construct messages and the code allocation note ([a60d245](https://github.com/danfma/metano/commit/a60d245b1c489b3e21e8e19893cfcb016f3479fb)), closes [#439](https://github.com/danfma/metano/issues/439)
* classify boxed-value slots once, format text and unbox storage ([#335](https://github.com/danfma/metano/issues/335)) ([2dbaf8e](https://github.com/danfma/metano/commit/2dbaf8ef62bed779619f38b5d86437d284755dd9))
* classify reordered this-chain arguments for Dart ([#25](https://github.com/danfma/metano/issues/25)) ([cd4aa12](https://github.com/danfma/metano/commit/cd4aa12570dfee351b8595ee4890a664579715f3)), closes [#572](https://github.com/danfma/metano/issues/572) [#591](https://github.com/danfma/metano/issues/591) [#592](https://github.com/danfma/metano/issues/592)
* close FR-019 guard gaps and interface property order ([#268](https://github.com/danfma/metano/issues/268)) ([70faa89](https://github.com/danfma/metano/commit/70faa89b3c51c826cf0de71003dc0970b344d9e2))
* close the extension import, receiver order and lifted operator gaps ([#25](https://github.com/danfma/metano/issues/25)) ([a8d5b3a](https://github.com/danfma/metano/commit/a8d5b3a2df2a12496c4c028264b93672fe1b78e1))
* close the int64 tree-path review findings ([#450](https://github.com/danfma/metano/issues/450)) ([dfc6e5e](https://github.com/danfma/metano/commit/dfc6e5e66710c99625d0ed568c0cbe549fbfffb5))
* close the round 1 re-review gaps in the 011h immutable collections ([#335](https://github.com/danfma/metano/issues/335)) ([df6a99a](https://github.com/danfma/metano/commit/df6a99ab14adabf5e7699332843750fee9ce97dc))
* close the stage 011h review blockers in the immutable collections ([#335](https://github.com/danfma/metano/issues/335)) ([74d9193](https://github.com/danfma/metano/commit/74d9193d59702db8695285b70e750545b4e0b010))
* collect the new-expression type arguments through the sink ([#450](https://github.com/danfma/metano/issues/450)) ([bd5fa1a](https://github.com/danfma/metano/commit/bd5fa1a80e7a295cbd48c21f783265d0f2dc2b04))
* compare a plain struct by its fields behind object and interface fields ([#674](https://github.com/danfma/metano/issues/674)) ([c73c643](https://github.com/danfma/metano/commit/c73c643523919986c3f234c29abd744dc1fdf833))
* compare an array behind object or a type parameter element by element ([#674](https://github.com/danfma/metano/issues/674)) ([d72a476](https://github.com/danfma/metano/commit/d72a476f7aa33e5fc56f3b201828610dc8189d32))
* compare and hash a Temporal.Duration safely in valueEquals ([#651](https://github.com/danfma/metano/issues/651)) ([f18edf8](https://github.com/danfma/metano/commit/f18edf89aa1c4a40598392467f6893f049145ebe))
* compare boxes strictly in objectEquals ([#335](https://github.com/danfma/metano/issues/335)) ([3b6ad35](https://github.com/danfma/metano/commit/3b6ad3503c23d30ed6159d57d675a19269c59198))
* compare double, float and generic record fields by value in generated equality ([#674](https://github.com/danfma/metano/issues/674)) ([2a16a18](https://github.com/danfma/metano/commit/2a16a18abe96dde0e7592eb1bcaf75f93c90175b))
* compare equality guard values as .NET does and map them only for value kinds ([#651](https://github.com/danfma/metano/issues/651)) ([09e5192](https://github.com/danfma/metano/commit/09e51924c56d5824b0d55e9284dee2ed72cd3f65))
* compare guard values and pass caller expressions as .NET does ([#651](https://github.com/danfma/metano/issues/651)) ([156b28a](https://github.com/danfma/metano/commit/156b28ad8430c4afffd4fdd1d11ecdb5504f6fd7))
* compare open-typed record fields as EqualityComparer.Default through defaultEquals ([#674](https://github.com/danfma/metano/issues/674)) ([387a5a1](https://github.com/danfma/metano/commit/387a5a1dde576bfe1c4a2771167dfe003e6662ab))
* **compiler:** integrate H/J collections ([#335](https://github.com/danfma/metano/issues/335)) ([1ddd140](https://github.com/danfma/metano/commit/1ddd140a934aab924ad1243e72478f5c7acb22dc))
* **compiler:** reach mapped collection member results ([#335](https://github.com/danfma/metano/issues/335)) ([8aa9c32](https://github.com/danfma/metano/commit/8aa9c327cbe480b01bbeb5b3b16f5ab9240c417b))
* **compiler:** skip implicit upcasts in reified cast triggers and fix test formatting ([#335](https://github.com/danfma/metano/issues/335)) ([4d25214](https://github.com/danfma/metano/commit/4d25214ec7769e7f0cae7515ca8cafa446db1e22))
* **compiler:** wave 5 fix round 2 for W5-10 items ([#335](https://github.com/danfma/metano/issues/335)) ([8d655da](https://github.com/danfma/metano/commit/8d655da00f4ace33c5a129f1f56d35b10fa20df2))
* complete the ClrTypeName move the rebase half-reverted ([#506](https://github.com/danfma/metano/issues/506)) ([43505ec](https://github.com/danfma/metano/commit/43505ec277b4d9e0436720cbb673e40dd45eefad))
* configure decimal.js to System.Decimal precision and rounding ([#465](https://github.com/danfma/metano/issues/465)) ([0302ec9](https://github.com/danfma/metano/commit/0302ec9c391b202364a6a7ad41bbbf09bd26dcbb))
* construct and parse TimeSpan, DateTimeOffset, Guid and decimal as .NET does ([#673](https://github.com/danfma/metano/issues/673)) ([1e16fe8](https://github.com/danfma/metano/commit/1e16fe8b07080d9feaa194dfa7d2784f2a22756d))
* construct set and dictionary collection expressions from one iterable ([#538](https://github.com/danfma/metano/issues/538)) ([6b3e840](https://github.com/danfma/metano/commit/6b3e840a528aa690083486d9e3c09290b9e4888f))
* convert a char operand of an explicit user conversion once ([#599](https://github.com/danfma/metano/issues/599)) ([833bb5b](https://github.com/danfma/metano/commit/833bb5b63c474d16a30e0bf433d9f67fc53cbd02))
* convert a long ?? operand and a char read as double before formatting ([#308](https://github.com/danfma/metano/issues/308)) ([19f53ab](https://github.com/danfma/metano/commit/19f53ab803e5403bbaf51f4661232c970371b037))
* convert the elements of a cast tuple literal where they are written ([#450](https://github.com/danfma/metano/issues/450)) ([8a80779](https://github.com/danfma/metano/commit/8a8077966049a41f9c7a14ad1bdad530b95885cf)), closes [#630](https://github.com/danfma/metano/issues/630) [#630](https://github.com/danfma/metano/issues/630)
* convert the tuple element of a foreach and type a nullable tuple literal ([#450](https://github.com/danfma/metano/issues/450)) ([ed75ed4](https://github.com/danfma/metano/commit/ed75ed4cae67e00d15af79056324ff265ba8a23a))
* convert tuples and spreads element by element across 64-bit integers ([#450](https://github.com/danfma/metano/issues/450)) ([56d381c](https://github.com/danfma/metano/commit/56d381c246c51e93d2899dbd10bc5b3658c7a516))
* correct the int64 JSON text-divergence notes ([#545](https://github.com/danfma/metano/issues/545)) ([e509ea7](https://github.com/danfma/metano/commit/e509ea7c6b9e5e9ac10f6e4b28da2c2d162ee718))
* cover every helper shadowing channel in the runtime alias pass ([#484](https://github.com/danfma/metano/issues/484)) ([678e018](https://github.com/danfma/metano/commit/678e018b79986d6de973a46680a9b66513c8ba98)), closes [#488](https://github.com/danfma/metano/issues/488)
* cover the review round-2 notes on the int64 tree path ([#450](https://github.com/danfma/metano/issues/450)) ([336448d](https://github.com/danfma/metano/commit/336448dff29342cc81164922413939d9ca89a2f6))
* decide a ToString format known only at run time in the formatter ([#323](https://github.com/danfma/metano/issues/323)) ([5806ab7](https://github.com/danfma/metano/commit/5806ab7375eae9b37809dfd6167a6dd5326f08f2))
* decide post-construction members per JSON contract ([#268](https://github.com/danfma/metano/issues/268)) ([1a9910c](https://github.com/danfma/metano/commit/1a9910c887dd1a399cc0da0a9c8c4d52599924da))
* decide Single overflow by the exact JSON text ([#268](https://github.com/danfma/metano/issues/268)) ([1f2afca](https://github.com/danfma/metano/commit/1f2afcaac38acb3d04fd1de2f4f0d82702b4ebbe))
* derive the Dart overload shape once and bind out-of-order arguments in one closure ([#25](https://github.com/danfma/metano/issues/25)) ([966e33b](https://github.com/danfma/metano/commit/966e33bd345c4bd5305a0c114fb5898ec58cb760))
* dispatch generic overload parameters without an object guard ([#440](https://github.com/danfma/metano/issues/440)) ([7741abb](https://github.com/danfma/metano/commit/7741abb07e0df6480482695e6609de9dbd111e90))
* drop `any` from the descriptor types and tidy the tree-shaking suites ([#335](https://github.com/danfma/metano/issues/335)) ([b13e7ad](https://github.com/danfma/metano/commit/b13e7adf44dbf51d16310313aa58eed4b95f8258))
* drop the unused payload parameter of non-reading JSON spec factories ([#480](https://github.com/danfma/metano/issues/480)) ([7cc6724](https://github.com/danfma/metano/commit/7cc6724bb22e13fc01b776bda23ce09afe5f08df))
* emit private protected members as protected and internal-tagged ([#445](https://github.com/danfma/metano/issues/445)) ([63722fe](https://github.com/danfma/metano/commit/63722fe3a8551bda9adeb94d9479d30f16dad0a8))
* emit valid Dart for [StringEnum] enums and clean up doc comments and the DateOnly format default ([#677](https://github.com/danfma/metano/issues/677)) ([5553313](https://github.com/danfma/metano/commit/55533138906608c12771e4a1ae17f8fe6465fbc9))
* end the catch chain at the first clause that takes everything ([#628](https://github.com/danfma/metano/issues/628)) ([a2ef339](https://github.com/danfma/metano/commit/a2ef339f1e48cc594679c415df3c61659e2520f9)), closes [#651](https://github.com/danfma/metano/issues/651)
* escape every Dart string literal through one escaper ([#651](https://github.com/danfma/metano/issues/651)) ([dde4277](https://github.com/danfma/metano/commit/dde4277fddd7b0e296da3ea18beeb1d1b32e24e0))
* escape the dollar sign in Dart string and char literals ([#651](https://github.com/danfma/metano/issues/651)) ([0665de9](https://github.com/danfma/metano/commit/0665de9e070ecbee191cdd3814d63d2a55455090))
* expand a self-referencing polymorphic base only once ([#268](https://github.com/danfma/metano/issues/268)) ([a1b6cf6](https://github.com/danfma/metano/commit/a1b6cf6db8821f1eafe50636caf90f424a417378))
* fill caller argument expressions for extension, initializer, Invoke and Emit calls ([#676](https://github.com/danfma/metano/issues/676)) ([31f81dc](https://github.com/danfma/metano/commit/31f81dc54994f2105cee0c6d370eda86c3a21163))
* fill caller expressions before params and pass the call-site default to foreign callees ([#651](https://github.com/danfma/metano/issues/651)) ([4544714](https://github.com/danfma/metano/commit/4544714652c2e0828fdae5e9b66527baf70fd360))
* find an inherited overload's override by its override chain ([#564](https://github.com/danfma/metano/issues/564)) ([1ba2180](https://github.com/danfma/metano/commit/1ba218005984bb72fef5c667ddebc3bf7f54d1da))
* find the receiver of a ?. ToString anywhere in a conditional chain ([#323](https://github.com/danfma/metano/issues/323)) ([2063f63](https://github.com/danfma/metano/commit/2063f63aab828d7ad4df25306d2340d81c23c354))
* finish stage 011h collection lowering and cleanup ([#335](https://github.com/danfma/metano/issues/335)) ([b439013](https://github.com/danfma/metano/commit/b439013a54bbffb91f842c40322943d55f57f66e))
* fold enum and char constants inside checked contexts ([#450](https://github.com/danfma/metano/issues/450)) ([e2a3542](https://github.com/danfma/metano/commit/e2a35420a7c665899e2323cdb0395eaad63f9bc7))
* fold integral constants inside checked contexts ([#450](https://github.com/danfma/metano/issues/450)) ([583e9ec](https://github.com/danfma/metano/commit/583e9ec4f7b9569aec59f25704f9ec38e76434ab))
* free only the Equals name for a struct's explicit IEquatable implementation ([#674](https://github.com/danfma/metano/issues/674)) ([1102259](https://github.com/danfma/metano/commit/1102259e75d9afc63a5f8a021a1c641a505345e9))
* gate the new range facts per target and fail the build on a dictionary entry store ([#639](https://github.com/danfma/metano/issues/639)) ([56f0ccb](https://github.com/danfma/metano/commit/56f0ccbf6774f1312cc5f7227c4677ec2aae5ffe))
* give an operator dispatcher the common return type of its overloads ([#450](https://github.com/danfma/metano/issues/450)) ([6e7fda2](https://github.com/danfma/metano/commit/6e7fda28b069b1c7279727bc19a7aedcff45566c)), closes [#600](https://github.com/danfma/metano/issues/600)
* give char, Guid and BigInteger fields a default and report a struct default that leaves a field unset ([#627](https://github.com/danfma/metano/issues/627)) ([5e86107](https://github.com/danfma/metano/commit/5e8610759f40201b6ac03417cdc8f71dc5e7031e))
* give custom converters a subtree without number texts ([#457](https://github.com/danfma/metano/issues/457)) ([b6a5ecb](https://github.com/danfma/metano/commit/b6a5ecb64d46f9708654f2c1ab82e6f61829af34))
* give ulong its own overload suffix and runtime check ([#450](https://github.com/danfma/metano/issues/450)) ([047715b](https://github.com/danfma/metano/commit/047715bba5ba77dcea752b811fbf900425568d27))
* group negative numeric literals in Dart receivers and negations ([#450](https://github.com/danfma/metano/issues/450)) ([dea7c63](https://github.com/danfma/metano/commit/dea7c633680d05564609f8d4184857113b2c6aa7))
* hash a bare bigint in valueHashCode like long.GetHashCode ([#450](https://github.com/danfma/metano/issues/450)) ([b878b5c](https://github.com/danfma/metano/commit/b878b5cb66942bff35a64af3d778cf0eb525b31a))
* honor or report interpolation format and alignment clauses ([#323](https://github.com/danfma/metano/issues/323)) ([9c6eb7e](https://github.com/danfma/metano/commit/9c6eb7e819ada32e8754f509631655f3f7e27145))
* honor the comparison of string.Replace ([#661](https://github.com/danfma/metano/issues/661)) ([b611aea](https://github.com/danfma/metano/commit/b611aeaecc8ef31d9232bb7132506babf9431313))
* import aliased origins under their alias and only the template parts a template prints ([#651](https://github.com/danfma/metano/issues/651)) ([040eeba](https://github.com/danfma/metano/commit/040eeba474b7420d314671a730359336d513dd15))
* import decimal.Parse's receiver under the name decimal.js exports ([#651](https://github.com/danfma/metano/issues/651)) ([ee84c0f](https://github.com/danfma/metano/commit/ee84c0ffa24880cbab74c7cd806fdaaa0ce97282))
* import ImmutableCollection for the immutable Clear mappings ([#651](https://github.com/danfma/metano/issues/651)) ([a74dab9](https://github.com/danfma/metano/commit/a74dab95410642fd9581b4a0d45ff8f8896a937f))
* import parameter defaults and keep BCL types in overload dispatchers ([#438](https://github.com/danfma/metano/issues/438)) ([712673e](https://github.com/danfma/metano/commit/712673e7ac98febc439bcb9ccce8d7c0212c6404))
* import Temporal for every type a JSON context's descriptors reference ([#496](https://github.com/danfma/metano/issues/496)) ([296f4e0](https://github.com/danfma/metano/commit/296f4e017b08a422793a181996cc96ed539dfa75)), closes [#479](https://github.com/danfma/metano/issues/479)
* import the runtime helpers a JSON context's factory casts spell ([#496](https://github.com/danfma/metano/issues/496)) ([c33112e](https://github.com/danfma/metano/commit/c33112eea5b8ef84dce3e870f3a8283a0988adb3))
* import the UUID type for a Guid local declared ahead of its assignment ([#484](https://github.com/danfma/metano/issues/484)) ([c8ea4ca](https://github.com/danfma/metano/commit/c8ea4cae7bd5eccde43cbd4c6dd0e9bc08f329ae))
* infer the type of a generic call that passes null to a non-nullable type argument ([#675](https://github.com/danfma/metano/issues/675)) ([754ff66](https://github.com/danfma/metano/commit/754ff66ea2f03945e7f67478b77e0135ad2e74fb))
* isolate decimal display scale ([#694](https://github.com/danfma/metano/issues/694)) ([3ee0994](https://github.com/danfma/metano/commit/3ee09949b77d46058612a33b34a09ec15ba5f5e6))
* join [Name]-spelled methods and keep a struct's IEquatable Equals(S) ([#674](https://github.com/danfma/metano/issues/674)) ([c8548a9](https://github.com/danfma/metano/commit/c8548a9c260a496046b2f0b5ba40ec71f289d22f))
* join an MS0063 method overload to its symbol without its out parameters only ([#569](https://github.com/danfma/metano/issues/569)) ([ad04c3a](https://github.com/danfma/metano/commit/ad04c3a9a8c796d43087c7c4cf7aacbd8c819f81))
* join synthesized value-equality members into the user overload group spelled like them ([#674](https://github.com/danfma/metano/issues/674)) ([b818259](https://github.com/danfma/metano/commit/b818259c27de30a2ab14d1ac95bb91617ef85f63))
* judge a fast-path name against every root that produces it ([#25](https://github.com/danfma/metano/issues/25)) ([35ce0b8](https://github.com/danfma/metano/commit/35ce0b80e8bd47bf30640471132801b11cce4011))
* judge interface re-implementations per root ([#25](https://github.com/danfma/metano/issues/25)) ([ee6534b](https://github.com/danfma/metano/commit/ee6534b345e05b3c2fb1d3fb7dd6c445f66de548))
* keep ?. and empty-format ToString calls and System.* projects as main printed them ([#323](https://github.com/danfma/metano/issues/323)) ([a80b4ea](https://github.com/danfma/metano/commit/a80b4ea07a6109cb404925e66c3d3c55f66e4426))
* keep a containerless class's static constructor report instead of throwing ([#681](https://github.com/danfma/metano/issues/681)) ([f633303](https://github.com/danfma/metano/commit/f633303c7423763f6f2f63786e37590da977c339))
* keep a skipped ulong default opaque in Number mode ([#450](https://github.com/danfma/metano/issues/450)) ([ce4c1f6](https://github.com/danfma/metano/commit/ce4c1f6205e7d4a15ed99de72302c33147c8f02f))
* keep a static get-only property the static constructor writes assignable ([#426](https://github.com/danfma/metano/issues/426)) ([b07a318](https://github.com/danfma/metano/commit/b07a31896941912195de545f11cfa8732f8c88f3))
* keep a static readonly field the static constructor writes assignable ([#426](https://github.com/danfma/metano/issues/426)) ([2b4e4c1](https://github.com/danfma/metano/commit/2b4e4c18b52a49516c85b9a3dc56cbfa65122559))
* keep an indexer assignment's value and the foreach temporaries apart ([#335](https://github.com/danfma/metano/issues/335)) ([ea4a33a](https://github.com/danfma/metano/commit/ea4a33aca10079c9a31c426247f746aff6eae9ce))
* keep both an export's own name and its alias when imports merge ([#651](https://github.com/danfma/metano/issues/651)) ([42e4cdc](https://github.com/danfma/metano/commit/42e4cdcf5b0be9c55f1017af28f8ae74c5199a05))
* keep C# argument order and gate direct constructor calls per target ([#25](https://github.com/danfma/metano/issues/25)) ([02735db](https://github.com/danfma/metano/commit/02735db09cda4464a377057ad847f74a000af9ac))
* keep conversion groups, root pins and non-dispatching types on [Name] ([#25](https://github.com/danfma/metano/issues/25)) ([f694625](https://github.com/danfma/metano/commit/f694625f560bb73589f815d1591c0b584910730c))
* keep defaults and params arrays working in overload dispatchers ([#438](https://github.com/danfma/metano/issues/438)) ([8578b30](https://github.com/danfma/metano/commit/8578b30079ba8e7ec8e2a7573a28e36428a62090))
* keep each import binding's type-only flag and every alias of a type ([#651](https://github.com/danfma/metano/issues/651)) ([073af2b](https://github.com/danfma/metano/commit/073af2bcd0ca1018aef5994fe4381525784130e6))
* keep every explicit IEquatable<T>.Equals on a struct for targets that name Equals ([#674](https://github.com/danfma/metano/issues/674)) ([f6e9a27](https://github.com/danfma/metano/commit/f6e9a27683995673ad4fcd761c35403b8393ee10))
* keep initializers and match STJ member reachability on read ([#268](https://github.com/danfma/metano/issues/268)) ([2f8d523](https://github.com/danfma/metano/commit/2f8d5238602cc75f52668148d4fd0118cadeab63))
* keep lifted dictionary-entry stores a warning ([#639](https://github.com/danfma/metano/issues/639)) ([71abb1b](https://github.com/danfma/metano/commit/71abb1b967b60e11f6db16eb7b8db74b5dc6271f))
* keep narrowing char casts comparing code units and centralize the char lowering rules ([#501](https://github.com/danfma/metano/issues/501)) ([38dffec](https://github.com/danfma/metano/commit/38dffec1e0bf0fc65f043efaf1a3cdeab71c994e))
* keep null comparers and treeless queryable stages running ([#648](https://github.com/danfma/metano/issues/648)) ([75df397](https://github.com/danfma/metano/commit/75df397357d79d4c938ae663e9640d3293913daf))
* keep null comparisons loose, override the initializer bridge, and read struct storage directly ([#696](https://github.com/danfma/metano/issues/696)) ([ac94bc6](https://github.com/danfma/metano/commit/ac94bc62257a5f3b656da9faec220f20f278f3ce))
* keep protected internal members visible to cross-package subclasses ([#445](https://github.com/danfma/metano/issues/445)) ([8b5150e](https://github.com/danfma/metano/commit/8b5150e8cedb2d6d0c7f862b01c0330d7c1c9892))
* keep protected overloads in the declaration files of mixed groups ([#445](https://github.com/danfma/metano/issues/445)) ([4f72faf](https://github.com/danfma/metano/commit/4f72fafd4988a89a960cde05528b3e5f06aa18a1)), closes [#474](https://github.com/danfma/metano/issues/474)
* keep sized arrays sound for type-parameter, decimal and zero-less enum elements ([#450](https://github.com/danfma/metano/issues/450)) ([2fb0a28](https://github.com/danfma/metano/commit/2fb0a286f74f53c6588e97829e41434dd002074e))
* keep span Sort(comparison) and cast string receivers working ([#657](https://github.com/danfma/metano/issues/657)) ([039eda1](https://github.com/danfma/metano/commit/039eda1501519d062cb15d7f46c9ed8451448f8f)), closes [#549](https://github.com/danfma/metano/issues/549)
* keep target shapes, store conversions and Dart forms for dynamic ([#335](https://github.com/danfma/metano/issues/335)) ([571a230](https://github.com/danfma/metano/commit/571a2300df0d37ebd6a461c38e4076ce483bd12e))
* keep Task struct fields null in the zero branch ([#25](https://github.com/danfma/metano/issues/25)) ([64d876b](https://github.com/danfma/metano/commit/64d876bdafbf57c22e91fae627cfa15a171e4b98))
* keep the argument order across out slots and delegate members ([#597](https://github.com/danfma/metano/issues/597)) ([03d2543](https://github.com/danfma/metano/commit/03d2543aa366ff4fb58dd74dff546d4818048946)), closes [#611](https://github.com/danfma/metano/issues/611)
* keep the argument order with overloaded out calls, omitted params collections and ambient delegates ([#597](https://github.com/danfma/metano/issues/597)) ([65ca2b7](https://github.com/danfma/metano/commit/65ca2b7ee6a6c5e63ea64011b8bfd92cab8bf305)), closes [#611](https://github.com/danfma/metano/issues/611)
* keep the Dart output of the unsupported user-operator shapes ([#599](https://github.com/danfma/metano/issues/599)) ([dec4497](https://github.com/danfma/metano/commit/dec4497633d2b08aa2f353b3e9d12b18a167583f))
* keep the declared element type of a list literal in TypeScript ([#590](https://github.com/danfma/metano/issues/590)) ([f066e19](https://github.com/danfma/metano/commit/f066e19da3d760bbc40ebee114d685f551dd7d5b))
* keep the earlier dictionary-entry diagnostics a warning ([#639](https://github.com/danfma/metano/issues/639)) ([f2989f5](https://github.com/danfma/metano/commit/f2989f5c4b71a0a60984ea073873371850167e86))
* keep the evaluation order of reordered named arguments on non-overloaded calls ([#597](https://github.com/danfma/metano/issues/597)) ([61b0d51](https://github.com/danfma/metano/commit/61b0d512dc67a42ca4d5643d0d333a2d06b5b63f)), closes [#611](https://github.com/danfma/metano/issues/611)
* keep the exception identity hooks apart from user members ([#651](https://github.com/danfma/metano/issues/651)) ([d749e0f](https://github.com/danfma/metano/commit/d749e0f5fe8ed4d2828ff950287e971560ad0b70))
* keep the formats main printed right and govern every BCL ToString format ([#323](https://github.com/danfma/metano/issues/323)) ([3dc1d33](https://github.com/danfma/metano/commit/3dc1d33f4d47e22f1eda8961bf081bd8099d2bb4))
* keep the implicit conversion of a cast tuple literal ([#450](https://github.com/danfma/metano/issues/450)) ([99e1274](https://github.com/danfma/metano/commit/99e1274bc2c36d27ad4662bb40f459a5cd535cb7)), closes [#630](https://github.com/danfma/metano/issues/630)
* keep the literal default module in the runtime helper reference ([#484](https://github.com/danfma/metano/issues/484)) ([226fee2](https://github.com/danfma/metano/commit/226fee2e572448e00dcf9020bad7768ee2ac53a3))
* keep the missing-value throw on every Nullable<T> read and unwrap cast ([#629](https://github.com/danfma/metano/issues/629)) ([5e9f6bb](https://github.com/danfma/metano/commit/5e9f6bb818cfb28d3f88d1fb355b7d09d07fc784))
* keep the native compound shifts and bind no receiver for them ([#639](https://github.com/danfma/metano/issues/639)) ([741f37e](https://github.com/danfma/metano/commit/741f37e1fb960393f36fcf20a5d98413936e0d5b)), closes [#549](https://github.com/danfma/metano/issues/549)
* keep the null guard of concatenation, list patterns and exception messages by declared type ([#649](https://github.com/danfma/metano/issues/649)) ([c7e961e](https://github.com/danfma/metano/commit/c7e961e411b3e8d3f938fc92821b866d61a16e4b)), closes [#674](https://github.com/danfma/metano/issues/674)
* keep the order of reordered arguments that run user code implicitly ([#592](https://github.com/danfma/metano/issues/592)) ([3a32c14](https://github.com/danfma/metano/commit/3a32c14254b7e02350b30ca814d0b852fb0b9760))
* keep the pure annotation of static fields through Biome and tsgo ([#335](https://github.com/danfma/metano/issues/335)) ([a4034ef](https://github.com/danfma/metano/commit/a4034ef80125b53a6515365d5254510ea17dcf6e))
* keep the read depth contract-scoped on every text path ([#457](https://github.com/danfma/metano/issues/457)) ([7950b08](https://github.com/danfma/metano/commit/7950b08ad843576850445a2a82d883948262cad4))
* keep the span calls that ran on main and drop null comparers ([#657](https://github.com/danfma/metano/issues/657)) ([7d82f06](https://github.com/danfma/metano/commit/7d82f0624c495f07185076ba95f445f41807ce9e))
* keep the struct stub constructor and name type initializers as .NET does ([#681](https://github.com/danfma/metano/issues/681)) ([7071ab9](https://github.com/danfma/metano/commit/7071ab971a2f3fdc130dcb2d56cfc193f2d2f81a))
* keep the synthesized equality members and rename the user method that shares their name ([#674](https://github.com/danfma/metano/issues/674)) ([b51df09](https://github.com/danfma/metano/commit/b51df09d835d316a7fa36d25f1a96821fd67418e))
* keep typed catches working for BCL calls that throw ([#651](https://github.com/danfma/metano/issues/651)) ([f16bc6a](https://github.com/danfma/metano/commit/f16bc6a8d388bd60b06a9e1fa41e6f2fca14a95d))
* keep uint and long enum key names past 2^31 when reading JSON ([#479](https://github.com/danfma/metano/issues/479)) ([aa0c394](https://github.com/danfma/metano/commit/aa0c394e67084ce18348fc83bc6527a0bab78419))
* lift nullable extension property read-modify-writes ([#497](https://github.com/danfma/metano/issues/497)) ([d60d23a](https://github.com/danfma/metano/commit/d60d23afbc2a7d95a0ad3dd0aebec4851ede8c4d))
* list side-effect modules under the package's own compiled tree ([#368](https://github.com/danfma/metano/issues/368)) ([50afba1](https://github.com/danfma/metano/commit/50afba1cd128a28890b601a1f836e720822c930f)), closes [package.json#sideEffects](https://github.com/danfma/package.json/issues/sideEffects)
* list the side-effect modules in package.json sideEffects ([#368](https://github.com/danfma/metano/issues/368), [#356](https://github.com/danfma/metano/issues/356)) ([ec46314](https://github.com/danfma/metano/commit/ec46314e2b179c0eeba1745a77e7747cd0b91364))
* lower a dictionary collection expression to a new Map ([#450](https://github.com/danfma/metano/issues/450)) ([11f649a](https://github.com/danfma/metano/commit/11f649ab5c6873f1591983c31a17e1c3726483cb))
* lower base object members to object's defaults without an emitted base ([#506](https://github.com/danfma/metano/issues/506)) ([af590b9](https://github.com/danfma/metano/commit/af590b9e013a09d14401d0bb6c4bcac67c3ca466))
* lower C# 12 primary constructors in constructor dispatchers ([#432](https://github.com/danfma/metano/issues/432)) ([dedb182](https://github.com/danfma/metano/commit/dedb182b4ff462c553870b210014cfff3fe31ad7))
* lower narrow enum casts as integers ([#708](https://github.com/danfma/metano/issues/708)) ([2497f43](https://github.com/danfma/metano/commit/2497f43ddadf16a29b1bb9885f927345d6a18b75))
* lower static constructors to class static blocks ([#426](https://github.com/danfma/metano/issues/426)) ([a14197a](https://github.com/danfma/metano/commit/a14197a863250d3c2e17e6b2c97fc3fccec004e2))
* lower target-typed default to the default of its type and the zero enum member ([#627](https://github.com/danfma/metano/issues/627)) ([13cbffa](https://github.com/danfma/metano/commit/13cbffaba717b40a034622e0c0145561616c0b99)), closes [#372](https://github.com/danfma/metano/issues/372) [#612](https://github.com/danfma/metano/issues/612) [#409](https://github.com/danfma/metano/issues/409)
* lower the array calls C# 14 binds to MemoryExtensions ([#657](https://github.com/danfma/metano/issues/657)) ([2e65ee6](https://github.com/danfma/metano/commit/2e65ee68fc372f64073879a3d06bb0ca90dd6714))
* lower the catch clauses of a try to one catch with a chain ([#628](https://github.com/danfma/metano/issues/628)) ([80361e7](https://github.com/danfma/metano/commit/80361e7716081dfbe292db1224bc391a49392b22))
* map int.Parse and the narrow integer, double and bool parsers ([#668](https://github.com/danfma/metano/issues/668)) ([6906cf9](https://github.com/danfma/metano/commit/6906cf94766bab97a255b1dca2b5ad77059de273))
* map internal members to public TypeScript members marked [@internal](https://github.com/internal) ([#445](https://github.com/danfma/metano/issues/445)) ([d48cae7](https://github.com/danfma/metano/commit/d48cae7b5d143e83051d0a7d79d4830e20f1097b))
* map nint and nuint to number in the TypeScript target ([#450](https://github.com/danfma/metano/issues/450)) ([4d57ce0](https://github.com/danfma/metano/commit/4d57ce0e3fc27aaf20a42379c037398e134c6b1d))
* map string members to runtime helpers with .NET argument semantics ([#661](https://github.com/danfma/metano/issues/661)) ([229454c](https://github.com/danfma/metano/commit/229454c47f15a1415f2c97e152db87d24ced8845))
* match .NET for LINQ Min, Max, MinBy, Sum and Average over empty, nullable, decimal and ordered sequences ([#618](https://github.com/danfma/metano/issues/618)) ([be5bf05](https://github.com/danfma/metano/commit/be5bf055a69350c93bb555c14c1ee87e1b3c06f0)), closes [#657](https://github.com/danfma/metano/issues/657)
* match .NET in enumFromRaw and emit an enum's underlying type ([#335](https://github.com/danfma/metano/issues/335)) ([11e9e8d](https://github.com/danfma/metano/commit/11e9e8d730ffa6724318ff972ff8702d07f575f3))
* match ImmutableArray's parameter names and empty insertRange to .NET 10 ([#335](https://github.com/danfma/metano/issues/335)) ([de1b233](https://github.com/danfma/metano/commit/de1b23397fc320f36c7385a5da31daea4828f0e2))
* name an override once in the visible overload group ([#564](https://github.com/danfma/metano/issues/564)) ([69671cf](https://github.com/danfma/metano/commit/69671cf85e6fa2c1db84caae91ffded179742df5))
* name methods by the method rule and stop quoting names in MS0057 ([#335](https://github.com/danfma/metano/issues/335)) ([7bbace5](https://github.com/danfma/metano/commit/7bbace5909e57e9851ecf546a5eb6c18f417cae6))
* name the constructors of an MS0063 group with out parameters ([#569](https://github.com/danfma/metano/issues/569)) ([a679f4e](https://github.com/danfma/metano/commit/a679f4ef545589ec7f80fd67f15d126e132e10e7))
* never label an interface entry abstract in the JSON factory message ([#489](https://github.com/danfma/metano/issues/489)) ([7101a5a](https://github.com/danfma/metano/commit/7101a5a278ce91d5fe22f9c6efcfc4ff987317f8))
* order dispatcher arms by derivation and fix four emission defects ([#677](https://github.com/danfma/metano/issues/677)) ([68d4883](https://github.com/danfma/metano/commit/68d4883fe0375eb159d9a5e384fb89a350ac85d1))
* order operator overloads and report catch-all generic overloads ([#440](https://github.com/danfma/metano/issues/440)) ([419753c](https://github.com/danfma/metano/commit/419753ced1434e7664c2c6b43e81dac6a8c41a67)), closes [#25](https://github.com/danfma/metano/issues/25)
* override the inherited getter of a nested type hidden with new ([#335](https://github.com/danfma/metano/issues/335)) ([e874e6b](https://github.com/danfma/metano/commit/e874e6b0bcf0d7d5cf8d141a09537ba4d645e071))
* parenthesize a cast before <= and the compound assignments that continue its type ([#335](https://github.com/danfma/metano/issues/335)) ([04bc89a](https://github.com/danfma/metano/commit/04bc89a5580390622a8c97fe092f85ad1b49ab53))
* parse dictionary keys into their CLR type when reading JSON ([#479](https://github.com/danfma/metano/issues/479)) ([4e6653e](https://github.com/danfma/metano/commit/4e6653e2bd264a2f4dd21b4d062c654b524a0abf))
* pin the fraction-digit boundary on the STJ side of the manifest ([#485](https://github.com/danfma/metano/issues/485)) ([bc2c3bf](https://github.com/danfma/metano/commit/bc2c3bf448e65663818c44cd246f93b69f2af31e))
* pin the interface call-site golden and the barrel MS0067 test ([#25](https://github.com/danfma/metano/issues/25)) ([a8f03e3](https://github.com/danfma/metano/commit/a8f03e30d2be5e9e9de57369bf8e55d8ea6aaa05))
* pin the MS0071 message and derive the runtime claims from the aliasable channels ([#484](https://github.com/danfma/metano/issues/484)) ([6866bd6](https://github.com/danfma/metano/commit/6866bd6f0051b5341e5fa7ee8eb8d77b4b458f3b))
* preserve .NET default value text ([#694](https://github.com/danfma/metano/issues/694)) ([d1afc36](https://github.com/danfma/metano/commit/d1afc363c1210b238651084d6be8b5e04578b315))
* preserve collection type arguments ([#335](https://github.com/danfma/metano/issues/335)) ([f7dfafb](https://github.com/danfma/metano/commit/f7dfafb65545e408a41a5a946e3ef61684e27186))
* preserve enum types in bound compound stores ([#708](https://github.com/danfma/metano/issues/708)) ([d46a8e5](https://github.com/danfma/metano/commit/d46a8e5343708018ed8fe39887c1512321a0f9ac))
* preserve package roots and forward smoke signals ([#706](https://github.com/danfma/metano/issues/706)) ([a0ad07e](https://github.com/danfma/metano/commit/a0ad07e686644181b3a5279d206fe60ad2637a34))
* print BigInteger's D unformatted and leave static ToString calls alone ([#323](https://github.com/danfma/metano/issues/323)) ([4163211](https://github.com/danfma/metano/commit/4163211dcdf82a1a3e613bb3e645f2516f331d83))
* print bool, double and float as .NET does in string conversions ([#308](https://github.com/danfma/metano/issues/308)) ([73b2e46](https://github.com/danfma/metano/commit/73b2e46646a17f55550c9ca310b15a78dfb090a0))
* print DateOnly's yyyy-MM-dd as its ISO text ([#323](https://github.com/danfma/metano/issues/323)) ([bb374da](https://github.com/danfma/metano/commit/bb374da6f1b07e812277d125433a93eed0cd1d7a)), closes [#657](https://github.com/danfma/metano/issues/657)
* quiet biome on the overload-behavior probe files ([#25](https://github.com/danfma/metano/issues/25)) ([1d0df9a](https://github.com/danfma/metano/commit/1d0df9af57b91a2bb7e782afe2e1e2acb2bc6b66))
* range-check enum dictionary keys by their underlying type ([#479](https://github.com/danfma/metano/issues/479)) ([701935e](https://github.com/danfma/metano/commit/701935eccfef62ba720ea25d4329643f73d69371))
* range-check temporal offsets and cap JSON fractions at 16 digits ([#485](https://github.com/danfma/metano/issues/485)) ([e668da3](https://github.com/danfma/metano/commit/e668da39e5af73762725a305a4f2a32f61858f7d))
* read a struct default's unset fields on the constructed type ([#627](https://github.com/danfma/metano/issues/627)) ([60c41d2](https://github.com/danfma/metano/commit/60c41d2856d889e286d7e233a93a46417a873dba))
* read every non-container slot's subtree as doubles in an exact tree ([#450](https://github.com/danfma/metano/issues/450)) ([a87b9a9](https://github.com/danfma/metano/commit/a87b9a953ca6a029eb34a4230a86a6e5f01d81ce))
* read list patterns on the runtime collections through count and get ([#335](https://github.com/danfma/metano/issues/335)) ([5689fc9](https://github.com/danfma/metano/commit/5689fc98385256bf751bcf13584b7501e34ad4e6))
* read Metano settings and assets after user BeforeTargets hooks ([#328](https://github.com/danfma/metano/issues/328)) ([6c6b5f8](https://github.com/danfma/metano/commit/6c6b5f83922f03070a4ef23c0e440b64c830eae0))
* read temporal JSON text exactly as System.Text.Json does ([#485](https://github.com/danfma/metano/issues/485)) ([60b33cd](https://github.com/danfma/metano/commit/60b33cd2adb9ed97def59709d9f408349dd510d4)), closes [#479](https://github.com/danfma/metano/issues/479)
* read the number of a decimal cast to double or float ([#308](https://github.com/danfma/metano/issues/308)) ([3148463](https://github.com/danfma/metano/commit/3148463465cc1451bd4e13852b71f922288c21f3))
* read the subtree of an object slot as doubles in an exact tree ([#450](https://github.com/danfma/metano/issues/450)) ([e9227fa](https://github.com/danfma/metano/commit/e9227faa0e9ea7112876a126fe3894b7b893d2a1))
* read untagged polymorphic JSON hierarchies like System.Text.Json ([#268](https://github.com/danfma/metano/issues/268)) ([ee5619b](https://github.com/danfma/metano/commit/ee5619b6765f3e2af6a5e2cab20f2b0fa5c928d9))
* rebind inherited factories per level and zero struct fields by type ([#25](https://github.com/danfma/metano/issues/25)) ([87c1bd6](https://github.com/danfma/metano/commit/87c1bd6ec7fcc30fa5e3633285079f0dfebddb8c))
* recognize re-implementations through the base's interface mapping ([#25](https://github.com/danfma/metano/issues/25)) ([7d47de3](https://github.com/danfma/metano/commit/7d47de3af5d2a727a1c8f8619c80170f8b80ef85))
* redirect Dart chains to their target, keep argument order and type arguments ([#25](https://github.com/danfma/metano/issues/25)) ([fef1736](https://github.com/danfma/metano/commit/fef173612b683f8c338bfc2325c835668d7468a4))
* reduce int shifts by the C# rule and settle the review of the 32-bit lowering ([#639](https://github.com/danfma/metano/issues/639)) ([3503b41](https://github.com/danfma/metano/commit/3503b4160228a1c2a706f39fa7aa1d5b86c0bf53)), closes [#549](https://github.com/danfma/metano/issues/549)
* refresh the sample README and drop a stray comment ([#450](https://github.com/danfma/metano/issues/450)) ([44bbeea](https://github.com/danfma/metano/commit/44bbeea62c44cbb9e3f73a8566079927a60e3159))
* regenerate the int64 goldens for the origin import spelling ([#450](https://github.com/danfma/metano/issues/450)) ([3945f20](https://github.com/danfma/metano/commit/3945f20e34a29414f159a62f474a56fd572047f8))
* reject decimals outside the System.Decimal domain on write ([#458](https://github.com/danfma/metano/issues/458)) ([b674f09](https://github.com/danfma/metano/commit/b674f09bd53626ab8c7b07269f0de0e86b3c97a1))
* reject JSON null for non-nullable value-type members and elements ([#471](https://github.com/danfma/metano/issues/471)) ([b83a142](https://github.com/danfma/metano/commit/b83a14283d479698130d0bb12e389480c50e9b34))
* **release:** keep the release notes out of the release commit message ([3053854](https://github.com/danfma/metano/commit/30538549f2da20ebd3887695f5c7ee01ffcad7c6))
* renumber the unaliasable helper collision to MS0071 ([#484](https://github.com/danfma/metano/issues/484)) ([a5964f9](https://github.com/danfma/metano/commit/a5964f9310f5427f11b569bbbb58555c0b3b8f5c)), closes [#510](https://github.com/danfma/metano/issues/510)
* repair the hello-world, sample-counter-v5 and sample-queryable-sqlite builds and gate them in CI ([#678](https://github.com/danfma/metano/issues/678)) ([3af8c61](https://github.com/danfma/metano/commit/3af8c611471229631b1bfda8b0c15bedb03984c0))
* report a collection access that needs temporaries at its source ([#335](https://github.com/danfma/metano/issues/335)) ([d165a00](https://github.com/danfma/metano/commit/d165a009d93a41fb3ee26cee1eaf92f984af33c1))
* report a kept explicit IEquatable beside a [Name]-spelled equals ([#674](https://github.com/danfma/metano/issues/674)) ([c87c7bd](https://github.com/danfma/metano/commit/c87c7bd1a551c2090c0254e1ed2dd8a0348f559d))
* report a late-bound Js.Code and harden the interop marker reads ([#335](https://github.com/danfma/metano/issues/335)) ([e8f3593](https://github.com/danfma/metano/commit/e8f359361840a890f350b62c3daeddc9ceaf372c))
* report a renamed replacing Equals beside a [Name]-spelled equals ([#674](https://github.com/danfma/metano/issues/674)) ([e332cde](https://github.com/danfma/metano/commit/e332cde4c86a409d6fdbabc4ae177fc77862269e))
* report a renamed replacing Equals under a joined base ([#674](https://github.com/danfma/metano/issues/674)) ([a3d7a17](https://github.com/danfma/metano/commit/a3d7a170f9535686d8973cd6b7d36702da3a4b87))
* report an array nested under a list interface inside an array conversion ([#335](https://github.com/danfma/metano/issues/335)) ([2bc1b24](https://github.com/danfma/metano/commit/2bc1b2440203a68e947c93f200a122821d142021))
* report branded 64-bit ambiguity on inherited dispatchers and reword the warning ([#541](https://github.com/danfma/metano/issues/541)) ([c941ec8](https://github.com/danfma/metano/commit/c941ec803b00bb034716231aaef34dbb3c2fe64d))
* report constructor parameters of interop types ([#450](https://github.com/danfma/metano/issues/450)) ([97fa83e](https://github.com/danfma/metano/commit/97fa83ebba4d3ce6f7dc5ab30bad38a90794a3bd))
* report direct dictionary views, reach cast array elements and JSON collection arguments ([#335](https://github.com/danfma/metano/issues/335)) ([ddf12ce](https://github.com/danfma/metano/commit/ddf12ce4fe0f77d7afdac1215570e45959b966c7))
* report folded value types in the struct branch ([#25](https://github.com/danfma/metano/issues/25)) ([a5ae874](https://github.com/danfma/metano/commit/a5ae8740d491cc361ce7a1943ec5e8ab4454dc51))
* report LINQ overloads the runtime does not implement ([#648](https://github.com/danfma/metano/issues/648)) ([b3eda9c](https://github.com/danfma/metano/commit/b3eda9cf95494f4db5d1582d851c17f035be0fa5))
* report MS0001 for a generic [PlainObject] test and keep GetType side effects ([#335](https://github.com/danfma/metano/issues/335)) ([32135e9](https://github.com/danfma/metano/commit/32135e9718087bd355967af79688dadc82a80489))
* report native array and dictionary view collection tests, slot converted arrays by source element ([#335](https://github.com/danfma/metano/issues/335)) ([48d5919](https://github.com/danfma/metano/commit/48d59192b0eff3c7725017ab3e843955293b75a7))
* report reordered Dart arguments instead of binding them in closures ([#25](https://github.com/danfma/metano/issues/25)) ([7786a9e](https://github.com/danfma/metano/commit/7786a9ecdcba881914d46efeafcf7e97b56d13f2))
* report two project types of one name that one file refers to ([#504](https://github.com/danfma/metano/issues/504)) ([60d9587](https://github.com/danfma/metano/commit/60d95873686ebb4ccbfa027172fb142520946694))
* reserve the [Import] facade bindings before the barrel claims fast paths ([#25](https://github.com/danfma/metano/issues/25)) ([87ac164](https://github.com/danfma/metano/commit/87ac164f4a226dc32a903585aab7ea56fe1f5708))
* resolve every BCL exception decision through one key and resolver ([#651](https://github.com/danfma/metano/issues/651)) ([eb602d7](https://github.com/danfma/metano/commit/eb602d720a12611f6ed670461f9fe4215b918aec))
* resolve user types named like BCL exports to their own module ([#477](https://github.com/danfma/metano/issues/477)) ([ad7e604](https://github.com/danfma/metano/commit/ad7e60454e1cf0985e7a637e7b0f4e3bff095d8c))
* resolve wave 5 fix round 1 blockers B1-B6 and R7 ([#335](https://github.com/danfma/metano/issues/335)) ([0267b5d](https://github.com/danfma/metano/commit/0267b5db432a67b380899ec5ea4c0d952b29875e))
* return the type default from OrDefault terminals over value elements ([#601](https://github.com/danfma/metano/issues/601)) ([abfa39b](https://github.com/danfma/metano/commit/abfa39ba820269aafbaa1dd003806171555946b8))
* reuse integer conversions and reductions for narrow enums ([#708](https://github.com/danfma/metano/issues/708)) ([88c2335](https://github.com/danfma/metano/commit/88c23353f39513885508194ee68bd1bf9ab45231))
* rewrite the object-default base call in the JSX and PlainObject passes ([#506](https://github.com/danfma/metano/issues/506)) ([aedbfd3](https://github.com/danfma/metano/commit/aedbfd36d95fce0d560bdd316a05a3d6bbc84709))
* round decimal ties by their position in the text ([#457](https://github.com/danfma/metano/issues/457)) ([2696634](https://github.com/danfma/metano/commit/2696634822b99fa81695d753d03de5e77fcb01ff))
* route nint and nuint Math statics to the 64-bit helpers ([#450](https://github.com/danfma/metano/issues/450)) ([96c6846](https://github.com/danfma/metano/commit/96c6846616a32128912ed6fcd852f4185a715a80)), closes [#515](https://github.com/danfma/metano/issues/515)
* run lazy static constructors on bypassing calls, struct reads and cycles ([#696](https://github.com/danfma/metano/issues/696)) ([22d5d94](https://github.com/danfma/metano/commit/22d5d948b7419a1353db9df0314b42c8e89299c6))
* run the struct prologue in every declared constructor and report slot name clashes ([#681](https://github.com/danfma/metano/issues/681)) ([f2ac2b9](https://github.com/danfma/metano/commit/f2ac2b91d353b3bd016161ab52e5b7dccf749581))
* run the user conversion of a cast followed by a numeric conversion ([#599](https://github.com/danfma/metano/issues/599)) ([dda7be1](https://github.com/danfma/metano/commit/dda7be1407661f127b5df51877d8eba6fa62e946))
* **runtime:** apply the part-1 review findings to the 011h classes ([#335](https://github.com/danfma/metano/issues/335)) ([75d6ee6](https://github.com/danfma/metano/commit/75d6ee6a8971f47c5f5de384d99f81557547be29))
* **runtime:** close H collection slots ([#335](https://github.com/danfma/metano/issues/335)) ([17f1c62](https://github.com/danfma/metano/commit/17f1c62a4ecd5b7f8c893f913b93b195935e7470))
* **runtime:** grow a full wrapped queue geometrically ([#335](https://github.com/danfma/metano/issues/335)) ([c378d5a](https://github.com/danfma/metano/commit/c378d5a4726c52bf284236f8168d771e965961de))
* **runtime:** hash a boxed enum as its raw value ([#335](https://github.com/danfma/metano/issues/335)) ([71b02c7](https://github.com/danfma/metano/commit/71b02c7749fe5827438009de37961368b14b86b0))
* **runtime:** isolate shared immutable empty storage ([#335](https://github.com/danfma/metano/issues/335)) ([e612467](https://github.com/danfma/metano/commit/e612467c7d667255f53ccb94e73750331f9191bf))
* **runtime:** keep box modules out of value-equality bundles ([#335](https://github.com/danfma/metano/issues/335)) ([e993740](https://github.com/danfma/metano/commit/e99374094cae4bf5c8c005d7769a1011be1a620c))
* **runtime:** preserve decimal constructor contracts ([#694](https://github.com/danfma/metano/issues/694)) ([838dd1c](https://github.com/danfma/metano/commit/838dd1c4442a49a5703b9c6ff954b5ed4242f9f3))
* **runtime:** preserve typed immutable empty identity ([#335](https://github.com/danfma/metano/issues/335)) ([fb294e1](https://github.com/danfma/metano/commit/fb294e16cc66bd6e86272fd64da097e40fdaab0a))
* **runtime:** prioritize known immutable slots ([#335](https://github.com/danfma/metano/issues/335)) ([b001a01](https://github.com/danfma/metano/commit/b001a01a6ff407e9b7982a05c27862cb591d382f))
* **runtime:** require exact immutable factory slots ([#335](https://github.com/danfma/metano/issues/335)) ([d9ef858](https://github.com/danfma/metano/commit/d9ef858b154dcd5200645bc7c2087cf0a42025e1))
* **runtime:** retain source slots in generic immutable helpers ([#335](https://github.com/danfma/metano/issues/335)) ([8084be4](https://github.com/danfma/metano/commit/8084be499422ea1dc64554037b344a45c0edc943))
* scope the 64-bit dispatch reorder and range-check type patterns ([#450](https://github.com/danfma/metano/issues/450)) ([2c4b88e](https://github.com/danfma/metano/commit/2c4b88e07d724e43505f98f9e86aaac689dc6bc2))
* share one miss-value policy and type the OrDefault terminals by overload ([#601](https://github.com/danfma/metano/issues/601)) ([aae9bf2](https://github.com/danfma/metano/commit/aae9bf284edd8afdca6baaedee03080522027fcc))
* skip a synthesized equality member a user member already names ([#674](https://github.com/danfma/metano/issues/674)) ([3419474](https://github.com/danfma/metano/commit/3419474fab2544e2292d72fef260178da3b6673a))
* skip the array length check for a constant non-negative size ([#651](https://github.com/danfma/metano/issues/651)) ([1a288d7](https://github.com/danfma/metano/commit/1a288d7498ef99dc9253157e7368f80dc1b9377b))
* skip the throwing JSON contracts when scanning factory cast types ([#496](https://github.com/danfma/metano/issues/496)) ([41a6ec0](https://github.com/danfma/metano/commit/41a6ec095fa24172a407e7b68cafd145f84b1fa1))
* spell a converted type by its CLR name in conversion names ([#600](https://github.com/danfma/metano/issues/600)) ([ff6a32a](https://github.com/danfma/metano/commit/ff6a32aa33710027bd30045dbdcdb91549d43e7e))
* spell the default of a struct through one core policy ([#627](https://github.com/danfma/metano/issues/627)) ([98b8c35](https://github.com/danfma/metano/commit/98b8c35241630da01b0c8b7d3e7338a93519f536))
* spread a string into its UTF-16 code units in TypeScript ([#588](https://github.com/danfma/metano/issues/588)) ([d995633](https://github.com/danfma/metano/commit/d995633586961d878fba1f842d03138043ee8cbb))
* state the abstractness in the non-constructible JSON factory message ([#489](https://github.com/danfma/metano/issues/489)) ([5f10cd2](https://github.com/danfma/metano/commit/5f10cd242c0859440b0502056113289c8e8f6013))
* stop the import collector resolving locally bound names to exports ([#655](https://github.com/danfma/metano/issues/655)) ([0fa0d54](https://github.com/danfma/metano/commit/0fa0d54241873265509df427a6acbfec9236854c))
* tag each overload signature from its own declaration ([#445](https://github.com/danfma/metano/issues/445)) ([2e76ceb](https://github.com/danfma/metano/commit/2e76ceb9ec9aad287abb1164f8b5cb5213c6c7c7))
* tag internal companion keys for stripInternal and compute the __proto__ key ([#335](https://github.com/danfma/metano/issues/335)) ([8644f43](https://github.com/danfma/metano/commit/8644f43f248c9e37dd1f1b828d69823628734c72))
* test decimal type patterns with instanceof Decimal ([#505](https://github.com/danfma/metano/issues/505)) ([2fd0885](https://github.com/danfma/metano/commit/2fd08852fa2a124c53ad34d77dc921facec31297))
* test decimals by tag and type every primitive descriptor ([#335](https://github.com/danfma/metano/issues/335)) ([3ae718c](https://github.com/danfma/metano/commit/3ae718cdff4c9f8a3e08d78a3f1d62c8b1fc02da))
* test exact primitives, decimals and enums by one rule ([#335](https://github.com/danfma/metano/issues/335)) ([60017bf](https://github.com/danfma/metano/commit/60017bf7474cc9c0fdd202b1efe9a795221175b7))
* test temporal values inline by their toStringTag in dispatchers and guards ([#335](https://github.com/danfma/metano/issues/335)) ([625a350](https://github.com/danfma/metano/commit/625a3509eee917edddc67fa8ecbf43dcf1d775a4))
* throw InvalidCastException when asList casts a primitive ([#335](https://github.com/danfma/metano/issues/335)) ([d0b7686](https://github.com/danfma/metano/commit/d0b7686b1474c1f0258b0f33a9d152e28efad37a))
* throw on a missing nullable in an explicit tuple conversion ([#450](https://github.com/danfma/metano/issues/450)) ([ca4ba4f](https://github.com/danfma/metano/commit/ca4ba4fb603dc39c42dd0a8391d4a43ae598f9e2))
* throw when a foreach element misses a non-nullable loop variable ([#488](https://github.com/danfma/metano/issues/488)) ([e6462cd](https://github.com/danfma/metano/commit/e6462cd23cc381d0d3414ebdea809968aebddc93))
* treat an explicit IEquatable Equals as a type's own equality ([#651](https://github.com/danfma/metano/issues/651)) ([a78d95b](https://github.com/danfma/metano/commit/a78d95b2674612478ec96744e33669e9d44e2998))
* truncate float-to-int conversions like C# ([#450](https://github.com/danfma/metano/issues/450)) ([637d413](https://github.com/danfma/metano/commit/637d413e25d3981860fb18689076c784a14416cb))
* turn a JS -0 into 0 when an integer becomes a decimal ([#599](https://github.com/danfma/metano/issues/599)) ([74d5437](https://github.com/danfma/metano/commit/74d5437589cd8d9a59f6485ae4a0ab01de539e10))
* type a KeyValuePair as a read-only tuple ([#335](https://github.com/danfma/metano/issues/335)) ([17443b5](https://github.com/danfma/metano/commit/17443b5a88262e16886b83e85cc679dd5759c9d0))
* type and check explicit reference downcasts ([#669](https://github.com/danfma/metano/issues/669)) ([7d1dcc4](https://github.com/danfma/metano/commit/7d1dcc4676076b08114005726008bbffd2ce5a48))
* type JSON runtimeType links of closed generic contracts ([#335](https://github.com/danfma/metano/issues/335)) ([052dd50](https://github.com/danfma/metano/commit/052dd5004ee50b296cd663ba8e3294764feb3020))
* type nullable OrDefault defaults and print the Dart BigInteger zero ([#601](https://github.com/danfma/metano/issues/601)) ([f750071](https://github.com/danfma/metano/commit/f75007168874bdcd08b0193d7d53fe500a2495f7))
* type the overriding getter of a hidden nested type as its own ([#335](https://github.com/danfma/metano/issues/335)) ([9ed1ca2](https://github.com/danfma/metano/commit/9ed1ca2dfec387bdc867643c4bae2f1550b76f3f))
* type-check generated array, list and string element reads under noUncheckedIndexedAccess ([#670](https://github.com/danfma/metano/issues/670)) ([615f97e](https://github.com/danfma/metano/commit/615f97efc41dd81a865c59a1d2e1665b2fbffade))
* **typescript:** emit every conversion static and override redeclared operator helpers ([#599](https://github.com/danfma/metano/issues/599)) ([e7f3024](https://github.com/danfma/metano/commit/e7f3024bc1b4cd1e0a5db3c96d4809ac153abcf7)), closes [#600](https://github.com/danfma/metano/issues/600)
* unbox enum boxes like the CLR and decompose 64-bit flags exactly ([#335](https://github.com/danfma/metano/issues/335)) ([2e0ff0c](https://github.com/danfma/metano/commit/2e0ff0c2e8d408bf4811a1ed2ef1792394c3fb3f))
* unify the dispatcher generic gate and pin the cast assertions ([#25](https://github.com/danfma/metano/issues/25)) ([f49a004](https://github.com/danfma/metano/commit/f49a00420bfba09ca34c4bd43b4f89e5c976ed0a)), closes [#547](https://github.com/danfma/metano/issues/547)
* unwrap every nullable element of a cast tuple literal ([#450](https://github.com/danfma/metano/issues/450)) ([431e9e6](https://github.com/danfma/metano/commit/431e9e6686f3bdb37d681e06d928cc9d29a25527))
* warn when a struct drops its explicit IEquatable implementations ([#674](https://github.com/danfma/metano/issues/674)) ([1546772](https://github.com/danfma/metano/commit/154677263ec8663d6cd2a4c92860956fd01c3ca4))
* widen and reword the dropped-IEquatable warning ([#674](https://github.com/danfma/metano/issues/674)) ([dc6b9e9](https://github.com/danfma/metano/commit/dc6b9e9742bce8d086a619b8a98ee7d31ddac0a2))
* write back raw decimal values read without a type ([#268](https://github.com/danfma/metano/issues/268)) ([af73a68](https://github.com/danfma/metano/commit/af73a687246efb963a8b3aadf72eec19855a0677))
* write the type arguments of the collection factories ([#335](https://github.com/danfma/metano/issues/335)) ([751bcbd](https://github.com/danfma/metano/commit/751bcbdae82299d429b45413154bc3dc79688345))
* write TimeOnly JSON like System.Text.Json ([#268](https://github.com/danfma/metano/issues/268)) ([b911463](https://github.com/danfma/metano/commit/b911463d3b7b74b4c5480ea7df659b902820b13e))

### ⚡ Performance

* check the decimal write domain from the decimal.js exponent ([#458](https://github.com/danfma/metano/issues/458)) ([32e07ed](https://github.com/danfma/metano/commit/32e07ed5849bb9a877e23d735b34dbfac99dc759))
* compile and cache JSON converter plans ([#456](https://github.com/danfma/metano/issues/456)) ([6e57db6](https://github.com/danfma/metano/commit/6e57db68a9fa65d1eb0459394d7d773cca674a96))
* mark short non-integer JSON numbers without copying their text ([#450](https://github.com/danfma/metano/issues/450)) ([f1be338](https://github.com/danfma/metano/commit/f1be3384c2d3684a0303690071a29a7b73e9c3cd)), closes [#457](https://github.com/danfma/metano/issues/457)
* **runtime:** grow the queue through push and wrap without modulo ([#335](https://github.com/danfma/metano/issues/335)) ([4a57854](https://github.com/danfma/metano/commit/4a578541f76cbf461d085f07600517574e41da4c))
* **runtime:** keep the queue as an array and a head index ([#335](https://github.com/danfma/metano/issues/335)) ([2bafc25](https://github.com/danfma/metano/commit/2bafc255102dcaebf14b73b716c1d21d46c5b3f8))
* **runtime:** look a hash-core key up once ([#335](https://github.com/danfma/metano/issues/335)) ([48d2197](https://github.com/danfma/metano/commit/48d219716c11b813c378f48a3606aab9d0c65b7a))

### ♻️ Refactor

* apply final review notes to constructor dispatch ([#432](https://github.com/danfma/metano/issues/432)) ([84ce4cc](https://github.com/danfma/metano/commit/84ce4ccafb8d418f2136341674e0512dd72e4895))
* apply final review notes to exact decimal reads ([#457](https://github.com/danfma/metano/issues/457)) ([2f10bd6](https://github.com/danfma/metano/commit/2f10bd603876eaa21eb785e83535735d7b07517b))
* apply final review notes to JSON member options ([#268](https://github.com/danfma/metano/issues/268)) ([6040055](https://github.com/danfma/metano/commit/60400554a0524b6a7c773c7729d49b29322da4b8))
* apply final review notes to JSON naming ([#268](https://github.com/danfma/metano/issues/268)) ([7a78381](https://github.com/danfma/metano/commit/7a7838109f232bc03a02ef084ff09e4faa6e50ce))
* apply final review notes to JSON null roots ([#268](https://github.com/danfma/metano/issues/268)) ([5c084f5](https://github.com/danfma/metano/commit/5c084f5052d6c842c802cf325335a939da3417e0))
* apply final review notes to overload dispatch ([#438](https://github.com/danfma/metano/issues/438)) ([184d91a](https://github.com/danfma/metano/commit/184d91ad3c150c3ef6e55e3e2a105dbebf29a9fc))
* apply final review notes to structural JSON polymorphism ([#268](https://github.com/danfma/metano/issues/268)) ([73126ac](https://github.com/danfma/metano/commit/73126acce620c07ba02e50c045ad95e9f8beae39))
* apply review notes to compiled JSON plans ([#456](https://github.com/danfma/metano/issues/456)) ([87210e8](https://github.com/danfma/metano/commit/87210e88b5962a55aac24f270eebf51c4f530f02))
* apply review notes to exact decimal reads ([#457](https://github.com/danfma/metano/issues/457)) ([4cb371f](https://github.com/danfma/metano/commit/4cb371f9b7607c945d7cb815886aed71606a0f70))
* apply review notes to exact decimal writes ([#458](https://github.com/danfma/metano/issues/458)) ([93f88ac](https://github.com/danfma/metano/commit/93f88ac802c35a06d06b853cdd16ae07cb7180cd))
* apply review notes to JSON read options ([#268](https://github.com/danfma/metano/issues/268)) ([710f64e](https://github.com/danfma/metano/commit/710f64ecc0f34d18c5b4b727b3935238cf620fb1))
* apply review notes to the JSON option diagnostics ([#268](https://github.com/danfma/metano/issues/268)) ([a525110](https://github.com/danfma/metano/commit/a5251106c0f37fc9d0823d2e45486c591fcc0c52))
* apply review notes to the overload dispatchers ([#438](https://github.com/danfma/metano/issues/438)) ([fe86300](https://github.com/danfma/metano/commit/fe86300feddca9cb90022fba8a54aeb14ff0a5ab))
* apply the 012b review notes ([#450](https://github.com/danfma/metano/issues/450)) ([99c2dab](https://github.com/danfma/metano/commit/99c2dab4260f9e6b514b156be517fc353343cbac))
* apply the 012d re-review notes ([#450](https://github.com/danfma/metano/issues/450)) ([ab88cfd](https://github.com/danfma/metano/commit/ab88cfd6fde7138af52d907246d09a55708c4860))
* apply the 012d review notes ([#450](https://github.com/danfma/metano/issues/450)) ([d5c6b17](https://github.com/danfma/metano/commit/d5c6b1708f6c6f14b18c7c1daa32b1ca4e2af8a3))
* apply the 013c re-review notes ([#25](https://github.com/danfma/metano/issues/25)) ([477bd05](https://github.com/danfma/metano/commit/477bd05272d5fe3b39c816c1add1ab312978beeb))
* apply the A2 review notes to the runtime rewrites ([#335](https://github.com/danfma/metano/issues/335)) ([a7b480e](https://github.com/danfma/metano/commit/a7b480e43aede55ddbf9b90db581ff1fa7a465e6))
* apply the backend review layout and structure findings ([4890106](https://github.com/danfma/metano/commit/48901060260b8b207b11eb7f1dd37be405f2666d))
* apply the review notes to member visibility ([#445](https://github.com/danfma/metano/issues/445)) ([918dfd0](https://github.com/danfma/metano/commit/918dfd0d358d7a340c82e02fd0f337c46e012b20))
* apply the review notes to the int64 groundwork ([#450](https://github.com/danfma/metano/issues/450)) ([37dfaf3](https://github.com/danfma/metano/commit/37dfaf3e46af9b1daa30b34678ad2506ba84112b))
* apply the review's smaller cleanups ([f969732](https://github.com/danfma/metano/commit/f9697320fd113ed92c3e9a30ee4f2d120653028c))
* build every exception test and argument list through the resolver ([#651](https://github.com/danfma/metano/issues/651)) ([f4deb52](https://github.com/danfma/metano/commit/f4deb525d4735f252836154c080ec6b7f682a9f6))
* carry the group cast state in the bridge context ([#685](https://github.com/danfma/metano/issues/685)) ([0de3184](https://github.com/danfma/metano/commit/0de3184cce2c05d761e862789c9668e27cc4e9c7))
* carry the updated element of an indexer update as one IR record ([#335](https://github.com/danfma/metano/issues/335)) ([ab1418c](https://github.com/danfma/metano/commit/ab1418cb04b93bba76af229bf217bc769782c882))
* check the grouped synthesized Equals capability at construction ([#685](https://github.com/danfma/metano/issues/685)) ([ea07979](https://github.com/danfma/metano/commit/ea0797992eadd167000220e0badff57d9a8a4b33))
* clear the staging leftovers the review of the flip found ([#450](https://github.com/danfma/metano/issues/450)) ([b9a21d9](https://github.com/danfma/metano/commit/b9a21d99a22c2e028a94f8024a629788dbc7cd27)), closes [#603](https://github.com/danfma/metano/issues/603) [#605](https://github.com/danfma/metano/issues/605)
* close the 012k checklist of the branded 64-bit dispatch warning ([#450](https://github.com/danfma/metano/issues/450)) ([4a2c8fd](https://github.com/danfma/metano/commit/4a2c8fdba5b8cc7dbd65033649de10be690d8095)), closes [#541](https://github.com/danfma/metano/issues/541)
* compare 011c collections through their legacy form ([#335](https://github.com/danfma/metano/issues/335)) ([ed62484](https://github.com/danfma/metano/commit/ed6248419c8e48c4ca15db202895e753b03c789f))
* compare synthesized signatures structurally ([#674](https://github.com/danfma/metano/issues/674)) ([0a120ee](https://github.com/danfma/metano/commit/0a120eec19ca501d3d26e15646147c6afa2a3efe))
* configure the runtime Decimal as a pure clone ([#335](https://github.com/danfma/metano/issues/335)) ([5287af7](https://github.com/danfma/metano/commit/5287af734eff9cf07af3253d8fde3880fcad3482))
* decide the dispatcher common return type in one place ([#450](https://github.com/danfma/metano/issues/450)) ([b3e1143](https://github.com/danfma/metano/commit/b3e11436426366fe439d55367c9c7f34db73e9f6))
* decide throwing JSON factories through one predicate ([#496](https://github.com/danfma/metano/issues/496)) ([6369e6e](https://github.com/danfma/metano/commit/6369e6ec4706870a7e589776064313ef4937ecbc))
* declare the conversion properties before the static predicates ([#639](https://github.com/danfma/metano/issues/639)) ([e129eff](https://github.com/danfma/metano/commit/e129eff44092c9d3390033545d48402c570376cb))
* declare the transform context's lazy fields at the top of the class ([#651](https://github.com/danfma/metano/issues/651)) ([304dce1](https://github.com/danfma/metano/commit/304dce1b1e4c43ec1271900bedf51a9aadf92e4d))
* delete the Number-mode branches and the staged runtime names ([#450](https://github.com/danfma/metano/issues/450)) ([fe11766](https://github.com/danfma/metano/commit/fe11766e62328bdd6ee51976e7b7a400a6e929c5))
* discard a group cache entry without its checked casts ([#685](https://github.com/danfma/metano/issues/685)) ([666a567](https://github.com/danfma/metano/commit/666a567c9000274713270b0a3b919df9d7beb500))
* drop the dead JsCallable conjunct of the direct-call gate ([#536](https://github.com/danfma/metano/issues/536)) ([82997e1](https://github.com/danfma/metano/commit/82997e185bf041779a0772f429a6275fb2747fdc))
* evaluate nothing at load in the runtime modules ([#335](https://github.com/danfma/metano/issues/335)) ([740be6a](https://github.com/danfma/metano/commit/740be6a6617c51de282e408cdc333eca462228c8))
* extract the cast import-cycle pass from TypeTransformer ([37ee43e](https://github.com/danfma/metano/commit/37ee43ea878ce7d3630cc3569ad81ebb70a18c35)), closes [#669](https://github.com/danfma/metano/issues/669)
* fold IrRecordEqualityOverrides into IrValueEqualitySynthesis ([#685](https://github.com/danfma/metano/issues/685)) ([f784a88](https://github.com/danfma/metano/commit/f784a882dbe16ee4c9018eb5403bd9bfd79099bb))
* fold the group name into OverloadGroupNaming ([#685](https://github.com/danfma/metano/issues/685)) ([b53d42c](https://github.com/danfma/metano/commit/b53d42c6a6a7cec484c269b66e5daca74bbff988))
* fold the host cache key checks into a CacheRunKey ([5caec3c](https://github.com/danfma/metano/commit/5caec3c957d7afcf9ed0e5acf10460e10171f9c1))
* gate native collections once at the extraction dispatch sites ([#335](https://github.com/danfma/metano/issues/335)) ([afd1d7b](https://github.com/danfma/metano/commit/afd1d7b89b7683a7f48f341905eb711c5d40d919))
* give mapNullable an owner shared by the lifted conversions ([#685](https://github.com/danfma/metano/issues/685)) ([ee99e40](https://github.com/danfma/metano/commit/ee99e405ed253a9114e4b62b9976ce7d33f7531d))
* give the comparer parameter name its own type ([#657](https://github.com/danfma/metano/issues/657)) ([a31f132](https://github.com/danfma/metano/commit/a31f13292d8df1413f9359521c4efc46d5a5eb89))
* give the emitted-type predicates and the group name a neutral home ([#685](https://github.com/danfma/metano/issues/685)) ([5885e2d](https://github.com/danfma/metano/commit/5885e2d4efcb09bc05680f97876d800c1ebf840a))
* give the runtime UUID and ImmutableCollection the companion shape ([#335](https://github.com/danfma/metano/issues/335)) ([e5fd877](https://github.com/danfma/metano/commit/e5fd8773157ecf051a63d391d4812a96a14e4a4e))
* govern only BCL ToString formats and name the format-string port ([#323](https://github.com/danfma/metano/issues/323)) ([1212053](https://github.com/danfma/metano/commit/12120539e646244b0179f7f4dbf0ce7bb33b52d9)), closes [#662](https://github.com/danfma/metano/issues/662)
* hand AdoptCachedOutput the restored state as one record ([0be2d5c](https://github.com/danfma/metano/commit/0be2d5cf7094325ae8cfec62616a3fc374369825))
* hand the setup facts to the group transforms as one record ([#685](https://github.com/danfma/metano/issues/685)) ([54d7c48](https://github.com/danfma/metano/commit/54d7c48fdae9f39878d5807b4cf8c94a136ace26))
* isolate runtime tests and goldens ([#707](https://github.com/danfma/metano/issues/707)) ([786b270](https://github.com/danfma/metano/commit/786b270c9577eacaa18796db0d242928d4f7b5eb))
* keep one name map and one ReplacesEquals facade for value equality ([#674](https://github.com/danfma/metano/issues/674)) ([7387b35](https://github.com/danfma/metano/commit/7387b35e016b6d9d6e480a6d9f2e623d345262e6))
* keep one return type on operator dispatchers and finish the review cleanups ([#450](https://github.com/danfma/metano/issues/450)) ([0a02552](https://github.com/danfma/metano/commit/0a025528df610a06e2574c6bfd6212bf1247422d)), closes [#600](https://github.com/danfma/metano/issues/600) [#601](https://github.com/danfma/metano/issues/601) [#606](https://github.com/danfma/metano/issues/606)
* keep one rule per 64-bit enum representation ([#701](https://github.com/danfma/metano/issues/701)) ([27dc145](https://github.com/danfma/metano/commit/27dc145eb29823cbff0a5bae475acef8c41027de))
* keep the setup facts with TypeTransformer's other members ([#685](https://github.com/danfma/metano/issues/685)) ([5bc18d3](https://github.com/danfma/metano/commit/5bc18d32839a6f6f3495b0815c5cd0380940d02f))
* keep the SwitchExpressionException texts in one place ([#651](https://github.com/danfma/metano/issues/651)) ([0876c7b](https://github.com/danfma/metano/commit/0876c7b08e2f27d1fc6b0645143c34a6db2812fe))
* leave the queryable tree decision to the TypeScript bridge ([#648](https://github.com/danfma/metano/issues/648)) ([491a223](https://github.com/danfma/metano/commit/491a2237a394c43a500c7e3fe6062b3d1f6a0657)), closes [#657](https://github.com/danfma/metano/issues/657) [#657](https://github.com/danfma/metano/issues/657)
* let the cast import-cycle pass read the checked casts its callback returns ([eaf0118](https://github.com/danfma/metano/commit/eaf0118f226f023015f1038b3cd709cf5d1d0b4a))
* let the claims registry own the companion plan and report its renames ([#569](https://github.com/danfma/metano/issues/569)) ([061308b](https://github.com/danfma/metano/commit/061308b41da77bac1763bec351871a2728e7920f))
* let the operator kind say whether it is checked ([#685](https://github.com/danfma/metano/issues/685)) ([b099d3c](https://github.com/danfma/metano/commit/b099d3c7b2cdacdad6eafc13bb90c9fee8fae21c))
* let the synthesized hashCode carry its HashCode import ([#685](https://github.com/danfma/metano/issues/685)) ([b326e6b](https://github.com/danfma/metano/commit/b326e6bbfdab849bdf55ae8f3c67d7703bc202ce))
* make the decimal target fact a positional NumericLoweringRules parameter ([#599](https://github.com/danfma/metano/issues/599)) ([4e2f253](https://github.com/danfma/metano/commit/4e2f253e413b21650d351290f948e3e2577afb65))
* make the operator kind a value object ([#685](https://github.com/danfma/metano/issues/685)) ([949578d](https://github.com/danfma/metano/commit/949578d1fda7589f59c0ae0fe64d89cc17e3b67c))
* mark every value type in the IR and polish the struct branch ([#25](https://github.com/danfma/metano/issues/25)) ([510d132](https://github.com/danfma/metano/commit/510d132b42ec9c65e33af05131ec7266558099eb))
* measure each class field once and cover the layout edges ([#682](https://github.com/danfma/metano/issues/682)) ([d8e6578](https://github.com/danfma/metano/commit/d8e6578c175ce840b32951da408344df0165d0a2))
* mirror the 011h runtime tests per module and drop a double cast ([#335](https://github.com/danfma/metano/issues/335)) ([54f3fef](https://github.com/danfma/metano/commit/54f3fefe21534b8252baa04c2b55018718c7551f))
* mirror the cast lowering in the foreach unwrap and share the nullable unwrap helper ([#488](https://github.com/danfma/metano/issues/488)) ([92e10a9](https://github.com/danfma/metano/commit/92e10a93e2ff63ad38ba6197a9e05983277bc4c3))
* move BarrelHoist into its own file ([#685](https://github.com/danfma/metano/issues/685)) ([9c86c4a](https://github.com/danfma/metano/commit/9c86c4aecd92ea7e9d65c2ee70be8e1c69c23176))
* move the facts naming and dispatch read onto the group member ([#685](https://github.com/danfma/metano/issues/685)) ([9f22ee8](https://github.com/danfma/metano/commit/9f22ee82fdc1688e7df8fd6ceed2c0bd7b09d039))
* move the numeric format policy behind a target capability ([#323](https://github.com/danfma/metano/issues/323)) ([e8550ab](https://github.com/danfma/metano/commit/e8550abb38ccdd381ad96701a30775a6f41c619b))
* move the whole-compilation validators out of TypeTransformer.TransformAll ([#685](https://github.com/danfma/metano/issues/685)) ([cabc401](https://github.com/danfma/metano/commit/cabc401050d51ef9939412dbdf17c688b58a0334)), closes [#696](https://github.com/danfma/metano/issues/696)
* name synthesized fast paths through the policy and skip repeated signatures structurally ([#674](https://github.com/danfma/metano/issues/674)) ([6a477da](https://github.com/danfma/metano/commit/6a477da25e3670b9cfd751917334557f47859f11))
* name the compound conditions of the collection extraction ([#335](https://github.com/danfma/metano/issues/335)) ([ca0da8d](https://github.com/danfma/metano/commit/ca0da8dba7cfcf82537266132f8b0271a7a0b47a))
* name the constructor signature-tag rule and its inputs ([#445](https://github.com/danfma/metano/issues/445)) ([bfe8d3d](https://github.com/danfma/metano/commit/bfe8d3dbc5a3fd9e65ec4158d9b51c883fa970cd))
* name the cross-package reachability rule for signature tags ([#445](https://github.com/danfma/metano/issues/445)) ([1305a30](https://github.com/danfma/metano/commit/1305a30fe6c36a88340b98ae8507c1059b0f8c89))
* name the default-application rules and hold the SwitchExpression texts apart ([#651](https://github.com/danfma/metano/issues/651)) ([5c70c32](https://github.com/danfma/metano/commit/5c70c32e4e1f37f60fb8e2b3bed75545b13b2b29))
* name the inline-code statement and ending predicates ([#335](https://github.com/danfma/metano/issues/335)) ([5f3cd27](https://github.com/danfma/metano/commit/5f3cd274b53949d88be8d5cb9d5ac4f3cacb5e92))
* name the JSON factory target instead of an explicitly typed ternary ([b2fae31](https://github.com/danfma/metano/commit/b2fae31e3644f4d60106c4771cd351753e3b2802))
* name the null-target test of a user cast ([#599](https://github.com/danfma/metano/issues/599)) ([47a8017](https://github.com/danfma/metano/commit/47a8017a4dbc06fd577e9c2c604fb7ecaefec6f0))
* name the parameter lookup of the raw mapped argument check ([#335](https://github.com/danfma/metano/issues/335)) ([cf8548d](https://github.com/danfma/metano/commit/cf8548d19cdc2bf1bc9ecb77a35553dd994fd28c))
* order the 011c bridge members and their blank lines ([#335](https://github.com/danfma/metano/issues/335)) ([2035b29](https://github.com/danfma/metano/commit/2035b29ecc8035a3dda95a987742337f5650cac7))
* pick an import's listed binding in one expression and share the values-first sort ([#651](https://github.com/danfma/metano/issues/651)) ([bd9938d](https://github.com/danfma/metano/commit/bd9938d7d4baea29586f13d9c24f11b06c7b39eb))
* print helper references through the HelperName wrapper ([#484](https://github.com/danfma/metano/issues/484)) ([f4a5078](https://github.com/danfma/metano/commit/f4a507862f65bca2e784f28c22275e0939d10d07))
* print try statements through a TsTryStatement node ([#335](https://github.com/danfma/metano/issues/335)) ([735ac31](https://github.com/danfma/metano/commit/735ac3135941092bae1801fa2ec00a22754d20a2)), closes [#651](https://github.com/danfma/metano/issues/651)
* read struct defaults from IR facts and tidy the claim pass ([#25](https://github.com/danfma/metano/issues/25)) ([c079887](https://github.com/danfma/metano/commit/c0798876a595fa949341c174d39cb7e179941419))
* read the $Type receiver of a mapped BCL template from the IR ([31b7f6d](https://github.com/danfma/metano/commit/31b7f6d9ff35af5414352a3ca8fb355384eebc30))
* read whether a method is an operator through one predicate ([#685](https://github.com/danfma/metano/issues/685)) ([338de0a](https://github.com/danfma/metano/commit/338de0a50499dc718672463153a0ceec1cfbbeb2))
* rename FieldWrites to MemberWrites ([73ba55e](https://github.com/danfma/metano/commit/73ba55e28169c08729149b7625aa12294bf9cd85))
* replace the namespace|name supertype string with a SupertypeKey value object ([7ff0041](https://github.com/danfma/metano/commit/7ff0041156f89354be5c32f11f105386e4d65c62))
* report the payload read from the JSON factory build ([#480](https://github.com/danfma/metano/issues/480)) ([0f3e920](https://github.com/danfma/metano/commit/0f3e920e586f4bb63e152b2a2b4a0007d20d0274))
* return the per-group transform run instead of assigning it outside ([#685](https://github.com/danfma/metano/issues/685)) ([855eaad](https://github.com/danfma/metano/commit/855eaadc63a41a6d81ee494052fb75c4b17287cf))
* route every collections reference through RuntimeCollections ([#335](https://github.com/danfma/metano/issues/335)) ([37a9914](https://github.com/danfma/metano/commit/37a99144c4ea72071aed5bc354ff6faf9028e82b))
* **runtime:** address the R1 frontend review of the collections ([#335](https://github.com/danfma/metano/issues/335)) ([d393dbb](https://github.com/danfma/metano/commit/d393dbbcbf538d4e36090e792e5ef4f494c05de7))
* **runtime:** build the sorted classes on the integrated 011c API ([#335](https://github.com/danfma/metano/issues/335)) ([8ec55a2](https://github.com/danfma/metano/commit/8ec55a275bf1314765b2042b68c93a2e72f706c1))
* separate the companion construction in IrToTsBrandedBridge ([#335](https://github.com/danfma/metano/issues/335)) ([408cd6c](https://github.com/danfma/metano/commit/408cd6cfcd403cd978b66d6c0cac7c9b00ed16be))
* separate the multi-line statements of the runtime type scan ([#335](https://github.com/danfma/metano/issues/335)) ([b8cef79](https://github.com/danfma/metano/commit/b8cef791db00535068eea345d017e76a96ff7e0a))
* share the char-code and UUID runtime references in the TypeScript bridges ([35acf5a](https://github.com/danfma/metano/commit/35acf5aecd1bf023de91b3b486465c34cc94e174))
* share the converted-type literal classification ([#450](https://github.com/danfma/metano/issues/450)) ([00fd993](https://github.com/danfma/metano/commit/00fd99364418d93428559b1bfa1c9288b4c19c8f))
* spell the module path of a generated file in one place ([#685](https://github.com/danfma/metano/issues/685)) ([58462aa](https://github.com/danfma/metano/commit/58462aa392debe4ba0e9f75cea893c93031642a3))
* split JSON member access enums and name their cases ([#268](https://github.com/danfma/metano/issues/268)) ([b2c194d](https://github.com/danfma/metano/commit/b2c194d125f5db7d73111c06f9a8692d97c5bb8e))
* split LazyTypeInitializerLowering into its guard and storage halves ([#685](https://github.com/danfma/metano/issues/685)) ([5a1aa3d](https://github.com/danfma/metano/commit/5a1aa3d9d9b7b6f5c858dbbc9ac066e6012be121))
* split MethodOverloadGroups into members, anchors, group and algorithm ([#685](https://github.com/danfma/metano/issues/685)) ([b83217f](https://github.com/danfma/metano/commit/b83217f54c0e0c6f801e6f3ac4309ff41b06e75b))
* state the grouped synthesized Equals as an explicit policy capability ([#685](https://github.com/danfma/metano/issues/685)) ([d23f64f](https://github.com/danfma/metano/commit/d23f64f8008756f9537f89e4f4e26f065ba42800))
* store the checked cast classes in the group cache entry ([#685](https://github.com/danfma/metano/issues/685)) ([9bd42cd](https://github.com/danfma/metano/commit/9bd42cd6d4600b226090bee2e18f0b12f9c26501))
* take the grouping policy in the extraction context's constructor ([#674](https://github.com/danfma/metano/issues/674)) ([5160b1c](https://github.com/danfma/metano/commit/5160b1c4bf9a93377906607659e6bed579f60152))
* test JSON cases, $R templates and temporal fields through one path ([#335](https://github.com/danfma/metano/issues/335)) ([30dd084](https://github.com/danfma/metano/commit/30dd084931f8c1e86e62389546c1e086cba7f56e))
* tidy the 013c evaluation-order names and docs ([#25](https://github.com/danfma/metano/issues/25)) ([e7cfa04](https://github.com/danfma/metano/commit/e7cfa047a2f7f6c4df246f556fc9cdf09bc1ba17))
* tidy the explicit IEquatable helpers and make type-ref equivalence total ([#674](https://github.com/danfma/metano/issues/674)) ([d09dc8d](https://github.com/danfma/metano/commit/d09dc8d8253cc5c79219760fe67e9d4cedb0798f))
* tidy the root-name claim docs ([#25](https://github.com/danfma/metano/issues/25)) ([b19d521](https://github.com/danfma/metano/commit/b19d521f471022e6b96d7d9983ca0dbc5527d91c))
* type the toDictionary default value selector by an overload ([#335](https://github.com/danfma/metano/issues/335)) ([917a81e](https://github.com/danfma/metano/commit/917a81e5da5bb724506425d2068fe9d604c93b1a))
* **typescript:** align the companion operator error and reuse IrMethodGroup members ([#600](https://github.com/danfma/metano/issues/600)) ([eca2dda](https://github.com/danfma/metano/commit/eca2dda5a83e035d78e2b482b0a507dd3a453cce))
* write negligible decimals as 0 on every path ([#458](https://github.com/danfma/metano/issues/458)) ([90be699](https://github.com/danfma/metano/commit/90be699e891486a3b12b44944d39234907de397f))

### 📝 Documentation

* add the 3.0 migration notes for interface tests, checked casts and boxing ([#335](https://github.com/danfma/metano/issues/335)) ([8da63cb](https://github.com/danfma/metano/commit/8da63cbce551e473ce6fe1b1d8829fe04a73a008))
* apply review notes to the .NET 10 retarget ([ac99bae](https://github.com/danfma/metano/commit/ac99baef347352177c24d44caa1275303b493331))
* close the overload factories spec review findings ([#25](https://github.com/danfma/metano/issues/25)) ([2e4a7d3](https://github.com/danfma/metano/commit/2e4a7d342ed1687d1f82365fae6357f97b2356d6))
* complete the 3.0 JSON migration notes ([#268](https://github.com/danfma/metano/issues/268)) ([bda6295](https://github.com/danfma/metano/commit/bda6295b33d8aabf90830283e4fe2d2453528733)), closes [#432](https://github.com/danfma/metano/issues/432)
* correct the native integer claims about 32-bit hosts and STJ nulls ([#529](https://github.com/danfma/metano/issues/529)) ([ed48980](https://github.com/danfma/metano/commit/ed48980c241d75f1b380dc7721f37da540af7547))
* correct the shape-list notes and list the Dart limitations ([#25](https://github.com/danfma/metano/issues/25)) ([37c2097](https://github.com/danfma/metano/commit/37c209713489d2b570b6d656ea738b44e3e03b29)), closes [#572](https://github.com/danfma/metano/issues/572) [#585](https://github.com/danfma/metano/issues/585) [#586](https://github.com/danfma/metano/issues/586) [#587](https://github.com/danfma/metano/issues/587)
* cover generic constraints and inherited multi-constructed interfaces ([#25](https://github.com/danfma/metano/issues/25)) ([19b2b93](https://github.com/danfma/metano/commit/19b2b93e3819c32aec57896458edb0f67bad9bb0))
* describe JSON null roots and their 3.0 migration ([#268](https://github.com/danfma/metano/issues/268)) ([90b9e30](https://github.com/danfma/metano/commit/90b9e304c0987d0f023eaf02e365bce01c916cae))
* describe template imports, TimeSpan equality and the current attribute set ([#651](https://github.com/danfma/metano/issues/651)) ([e90fe0f](https://github.com/danfma/metano/commit/e90fe0f2cbdc24a45d59a35b82e676c52b3dd0de))
* describe the companion object instead of the companion namespace ([#335](https://github.com/danfma/metano/issues/335)) ([dd6e1a5](https://github.com/danfma/metano/commit/dd6e1a52911f26d4453003077e29f98facd6e02c))
* describe the computed-read rule of the evaluation-order fallback ([#592](https://github.com/danfma/metano/issues/592)) ([516bb6a](https://github.com/danfma/metano/commit/516bb6a197ab05cb01b9b01e63211a324667e202))
* describe the hook order and the parent-side argument line ([#328](https://github.com/danfma/metano/issues/328)) ([591d4a7](https://github.com/danfma/metano/commit/591d4a777f1a77410c25567c0ba4a5d38ae5676e))
* describe what AsDynamic emits in TypeScript and Dart ([#335](https://github.com/danfma/metano/issues/335)) ([0e7b3c3](https://github.com/danfma/metano/commit/0e7b3c312e72cbb585c38c5486885da74e4188f0))
* document [Ignore] for a conversion to a type the target cannot name ([#600](https://github.com/danfma/metano/issues/600)) ([1a6b04b](https://github.com/danfma/metano/commit/1a6b04bc2492a7c6a71e15730ccce6beaec05873))
* document Js.Code and the escape hatches, and record the 011f status ([#335](https://github.com/danfma/metano/issues/335)) ([5e1b318](https://github.com/danfma/metano/commit/5e1b3186e981c1e3f978c4caac3a82f579268caf))
* document JSON null type names, struct members and divergences ([#268](https://github.com/danfma/metano/issues/268)) ([160e9e3](https://github.com/danfma/metano/commit/160e9e3c8f60ccc5d92e2894f2e4b11f6c5f9abb))
* document Metano.Build.TypeScript and the 3.0 migration ([#328](https://github.com/danfma/metano/issues/328)) ([18f75dd](https://github.com/danfma/metano/commit/18f75dd7b757d378d972ffcede36ac243d993721))
* document polymorphic JSON and update the baseline catalogs ([#268](https://github.com/danfma/metano/issues/268)) ([504d6cb](https://github.com/danfma/metano/commit/504d6cb0d1284e9079e0d36013e94c61e0993294))
* document the cost and the depth split of the 64-bit exact reads ([#450](https://github.com/danfma/metano/issues/450)) ([51f9342](https://github.com/danfma/metano/commit/51f9342714860fc500a8c8e5bda28a20505eaa1d))
* document the evaluation-order IIFE fallback in NFR-004 ([#534](https://github.com/danfma/metano/issues/534)) ([e33e833](https://github.com/danfma/metano/commit/e33e8336ef0822092de83e482a7d59b194658d06))
* document the exact 64-bit JSON reads ([#450](https://github.com/danfma/metano/issues/450)) ([fb435ee](https://github.com/danfma/metano/commit/fb435eea646b16aa6a4e2c4ec448599a8e0651bb))
* document the exception identity decisions and pending .NET failures ([#651](https://github.com/danfma/metano/issues/651)) ([a65be6a](https://github.com/danfma/metano/commit/a65be6a7735924c07a990f6721dd4b010ac7a475))
* document the overload naming rule, the 3.0 migration and the 013g landing ([#25](https://github.com/danfma/metano/issues/25)) ([3dfb800](https://github.com/danfma/metano/commit/3dfb800a9dc5a650441defffb20e8f4d36548f6f))
* document the unchecked dist and record the final 011c benchmark ([#335](https://github.com/danfma/metano/issues/335)) ([ad4a17e](https://github.com/danfma/metano/commit/ad4a17ee4a817c64a5bab747d81486c1cbfd6aab))
* drop a scratch path from DECIDED-25 k ([#268](https://github.com/danfma/metano/issues/268)) ([69e3bc3](https://github.com/danfma/metano/commit/69e3bc3338d49f13057838cd15c84d36d0dea402))
* drop the duplicated 013c diagnostic rows from the catalog ([#477](https://github.com/danfma/metano/issues/477)) ([8a10518](https://github.com/danfma/metano/commit/8a10518c5f32adbf8f0dd5606e48167b126e9872)), closes [#510](https://github.com/danfma/metano/issues/510)
* drop the last staging wording from the 012d landing note ([#450](https://github.com/danfma/metano/issues/450)) ([72bffb4](https://github.com/danfma/metano/commit/72bffb4f9070a1526a017a97ec1ee5bad5940ed8))
* drop the union guard registry from the docs and add the 011b migration notes ([#335](https://github.com/danfma/metano/issues/335)) ([5f5ed70](https://github.com/danfma/metano/commit/5f5ed70ea225051619d33219ea897d6a6808dcd5))
* limit the NFR-004 IIFE to reordered side-effecting arguments ([#534](https://github.com/danfma/metano/issues/534)) ([3149351](https://github.com/danfma/metano/commit/3149351618c54ca976a2bf718518c02e94d90522))
* list the barrel-scope MS0067 rename in the diagnostic catalog ([#25](https://github.com/danfma/metano/issues/25)) ([7748f6b](https://github.com/danfma/metano/commit/7748f6b7e7fb724af1182dc6109e35cf1c768331))
* list the overload spec decisions in order ([#25](https://github.com/danfma/metano/issues/25)) ([e0fcf3b](https://github.com/danfma/metano/commit/e0fcf3ba0006daaec4fbc7583d5f705eb8f53d9d))
* mark the Dart gate of the base overload call with [#549](https://github.com/danfma/metano/issues/549) ([#25](https://github.com/danfma/metano/issues/25)) ([3ff1f0b](https://github.com/danfma/metano/commit/3ff1f0bdcb1158b1217c77f4a2aed69523216d25))
* mark the two noisy over-budget R2 rows as provisional ([#335](https://github.com/danfma/metano/issues/335)) ([4e1140f](https://github.com/danfma/metano/commit/4e1140f7f66adc65e27b5f4e02c675870647ecb3))
* name the DateOnly key reader what it is ([#485](https://github.com/danfma/metano/issues/485)) ([d5c4fdc](https://github.com/danfma/metano/commit/d5c4fdc8a93645dc9365e9da5841a93801c81dba))
* name the per-target build packages in the backend rules ([#328](https://github.com/danfma/metano/issues/328)) ([00b4a15](https://github.com/danfma/metano/commit/00b4a15cdb5dff527cc0ca4e788eaa049319f9af))
* note that 64-bit enum values above 2^53 are not exact yet ([#335](https://github.com/danfma/metano/issues/335)) ([e688e1f](https://github.com/danfma/metano/commit/e688e1f9d2feadcd46fa158680774c77fdbe988e))
* note the Solid.For JsArray migration in the 3.0 changelog ([#335](https://github.com/danfma/metano/issues/335)) ([79346df](https://github.com/danfma/metano/commit/79346df21f3331e2e1cb6525e38ba6aab7864cc5))
* place FR-052 after [#323](https://github.com/danfma/metano/issues/323)'s FR-051 ([#651](https://github.com/danfma/metano/issues/651)) ([976ae40](https://github.com/danfma/metano/commit/976ae4034c2d7a870f79ced6d786a05979f775fa))
* point the overload-names-climb golden at [#504](https://github.com/danfma/metano/issues/504) and fix the 3.0 notes headings ([95b7adf](https://github.com/danfma/metano/commit/95b7adf3ed1ccd1794456a5b1e6e7f7289d155c9))
* point the quickstarts at AssertGolden and build before updating goldens ([#699](https://github.com/danfma/metano/issues/699)) ([65b91a7](https://github.com/danfma/metano/commit/65b91a78900b1460af055abc6026609890e61cb6))
* point the specs at release.config.mjs ([#491](https://github.com/danfma/metano/issues/491)) ([a659ffb](https://github.com/danfma/metano/commit/a659ffba86e7f8235f595004c2b651d2c52900e2))
* qualify the LINQ stage evaluation order and the queryable capture ([#632](https://github.com/danfma/metano/issues/632)) ([6a52a2e](https://github.com/danfma/metano/commit/6a52a2e782e21ab17c8dd709ede3b0c79d85dc5a))
* record [Name] on overloads in spec 013 and the docs ([#25](https://github.com/danfma/metano/issues/25)) ([538ccff](https://github.com/danfma/metano/commit/538ccff85ef13e428bc49d0356230dbaed1760ab))
* record interface and PlainObject polymorphism in spec 009 ([#268](https://github.com/danfma/metano/issues/268)) ([4f70bd7](https://github.com/danfma/metano/commit/4f70bd7fb688032658fcc52032d59ee80762c08e))
* record IrCollectionElement in the spec 011 data model ([#335](https://github.com/danfma/metano/issues/335)) ([7ecbcc2](https://github.com/danfma/metano/commit/7ecbcc2fb5864c3a1e19c3a53203b2d1d432de9d))
* record the 011c benchmark after the queue fix ([#335](https://github.com/danfma/metano/issues/335)) ([c72a6c3](https://github.com/danfma/metano/commit/c72a6c395532bb9ee45665c4bcd74ef5ddfed5c8))
* record the 011c benchmark and size budgets after the R1 decisions ([#335](https://github.com/danfma/metano/issues/335)) ([c1f7644](https://github.com/danfma/metano/commit/c1f764409ea51744c9709d57020445d5983b149a))
* record the 011g benchmark and finalize the NFR-001 budgets ([#720](https://github.com/danfma/metano/issues/720)) ([f5365a1](https://github.com/danfma/metano/commit/f5365a1bd8b290a578baa5ed5575fc346cf3b233))
* record the 012b Dart divergences, deferrals and BigInteger message ([#450](https://github.com/danfma/metano/issues/450)) ([ecae482](https://github.com/danfma/metano/commit/ecae482729c42c0546e4bfc1e71984a0ada9ac63))
* record the 012g BCL mappings in spec 012 and the baseline ([#450](https://github.com/danfma/metano/issues/450)) ([3d4cb14](https://github.com/danfma/metano/commit/3d4cb14c4cb34786436f832b9776a1f11b38b222))
* record the 012j matrix skips and the 012g gap fixes ([#538](https://github.com/danfma/metano/issues/538)) ([f820233](https://github.com/danfma/metano/commit/f820233f1ff195e54a662089e333b5c8d243fdb3)), closes [#479](https://github.com/danfma/metano/issues/479)
* record the 013a naming rules and IR shape in spec 013 ([#25](https://github.com/danfma/metano/issues/25)) ([94e0f36](https://github.com/danfma/metano/commit/94e0f36f02fd1ac80d11e8ee4cd1ef20af0b0285))
* record the 013f review outcome and the 013g migration notes ([#25](https://github.com/danfma/metano/issues/25)) ([57b648c](https://github.com/danfma/metano/commit/57b648c372e2ad8563d9198bcf86f0daa6318bdf)), closes [564-#567](https://github.com/danfma/564-/issues/567)
* record the 013g review fixes, the Dart limitations and accept ADR-0028 ([#25](https://github.com/danfma/metano/issues/25)) ([9a47eae](https://github.com/danfma/metano/commit/9a47eae5201d108368aa31d223bbcea3b435c9a9)), closes [#572](https://github.com/danfma/metano/issues/572) [#549](https://github.com/danfma/metano/issues/549)
* record the 64-bit mappings, JSON contract and 3.0 migration ([#450](https://github.com/danfma/metano/issues/450)) ([2e19234](https://github.com/danfma/metano/commit/2e19234dcf53d1b14df4bc37b60636c644702153))
* record the bigint flip in the matrix, guides and spec 012 ([#450](https://github.com/danfma/metano/issues/450)) ([38c9389](https://github.com/danfma/metano/commit/38c9389ca2c8f2d3997947d51ecfaa6b0921e133))
* record the catch chain as a partial delivery of spec 011 FR-015 ([#628](https://github.com/danfma/metano/issues/628)) ([cc8a2f3](https://github.com/danfma/metano/commit/cc8a2f386b9d0f00f2acdb012b909a30fa9db855))
* record the MS0034 break and the Dart parameter-shadow gap for 013g ([#25](https://github.com/danfma/metano/issues/25)) ([c459a91](https://github.com/danfma/metano/commit/c459a91358c6205f33184fd5d0d46ea6f4b740af))
* record the R2 collection measurements ([#335](https://github.com/danfma/metano/issues/335)) ([2645a1b](https://github.com/danfma/metano/commit/2645a1bab6f61c319ed63f3b32a29691001ae8b7))
* record the remaining R2 rows as provisional misses ([#335](https://github.com/danfma/metano/issues/335)) ([8effcc4](https://github.com/danfma/metano/commit/8effcc45ce69808210f5727577383ab5820b79a6))
* record the review fixes of the flip in the spec and the migration notes ([#450](https://github.com/danfma/metano/issues/450)) ([dffb6df](https://github.com/danfma/metano/commit/dffb6df5588ecb83dbbb6fb3a0bc5b9a0d454d5a))
* record the Roslyn 5.9.0 upgrade and the real reason the extension-indexer tests are skipped ([b2fffce](https://github.com/danfma/metano/commit/b2fffce10ae48bcf711a258e109364e3f2720a22)), closes [#523](https://github.com/danfma/metano/issues/523)
* record the TimeSpan equality, template import and Guid.Parse changes ([#651](https://github.com/danfma/metano/issues/651)) ([6d46399](https://github.com/danfma/metano/commit/6d46399c7c6edf7cf58310083b6306aad8ea6d51))
* renumber the caller argument expression requirement to FR-052 ([#651](https://github.com/danfma/metano/issues/651)) ([ed7be96](https://github.com/danfma/metano/commit/ed7be96051246e8b121361aaafd48d82fea9399a)), closes [#323](https://github.com/danfma/metano/issues/323)
* renumber the S6c decisions to DECIDED-24 ([#268](https://github.com/danfma/metano/issues/268)) ([9bf1038](https://github.com/danfma/metano/commit/9bf10388d6b3102ea6e09a1c9452a449ad21ff63))
* repair the alignment summary and name the BCL assembly rule's limit ([#323](https://github.com/danfma/metano/issues/323)) ([754da4e](https://github.com/danfma/metano/commit/754da4e93effa77e6d0d38d16c3a06a541f1ff57))
* revise the overload factories spec after review ([#25](https://github.com/danfma/metano/issues/25)) ([8d733dc](https://github.com/danfma/metano/commit/8d733dcdeca96db963fe8e70640bc8236b0a9a7d))
* reword the code allocation rule ([1415562](https://github.com/danfma/metano/commit/1415562650922f27addc16bb8c1f86b6b6f526b6))
* say where a settings-changing hook attaches ([#328](https://github.com/danfma/metano/issues/328)) ([37bdeb5](https://github.com/danfma/metano/commit/37bdeb5adebd40b9eb4d80a7192ef0d1e9999f44))
* scope the evaluation-order fallback to overload groups ([#592](https://github.com/danfma/metano/issues/592)) ([e47097c](https://github.com/danfma/metano/commit/e47097cf0dea5a370b159bdd92a42c8ea1e7dc4b))
* separate the long and BigInteger hashes in the hashCode rules ([#538](https://github.com/danfma/metano/issues/538)) ([0137e61](https://github.com/danfma/metano/commit/0137e610af6fd01e101efa43bf6a2eed0ffc7e18))
* **spec:** accept a raw enum value in object-operand tests until 011c ([#335](https://github.com/danfma/metano/issues/335)) ([a27d1c6](https://github.com/danfma/metano/commit/a27d1c67e2950181f00b1c27baf33eb0757b8750))
* **spec:** add the asList helper for list-interface casts from object ([#335](https://github.com/danfma/metano/issues/335)) ([3c2fb0e](https://github.com/danfma/metano/commit/3c2fb0e23f0d22ca83935df3b4d0a1cfbfb2f0e2))
* **spec:** add the char code unit requirements FR-071 to FR-073 ([#501](https://github.com/danfma/metano/issues/501)) ([e304437](https://github.com/danfma/metano/commit/e30443798bbb418c5fcdc85cd970956f5f6000ab))
* **spec:** add the constructor access modifier requirement ([#432](https://github.com/danfma/metano/issues/432)) ([7a15e5c](https://github.com/danfma/metano/commit/7a15e5c5652a4fb560c110d5503a0df7a024e901))
* **spec:** adopt the operator helper names and the Dart byte-identical stance ([#599](https://github.com/danfma/metano/issues/599)) ([c5046f5](https://github.com/danfma/metano/commit/c5046f5673ab32af0cd6322437188d28434bfbed)), closes [#600](https://github.com/danfma/metano/issues/600)
* **spec:** align 011 contracts with W5-5 ([#335](https://github.com/danfma/metano/issues/335)) ([4abcdbb](https://github.com/danfma/metano/commit/4abcdbbe12cab77d601ec6ae535de9e137e7ab8e))
* **spec:** align stage 011a with the shipped catch lowering and enum aliases ([#335](https://github.com/danfma/metano/issues/335)) ([9485a3c](https://github.com/danfma/metano/commit/9485a3ce8407efc6a4daf6bebcba46921047bf2e)), closes [#651](https://github.com/danfma/metano/issues/651) [#651](https://github.com/danfma/metano/issues/651)
* **spec:** align the 011h sorted sections with R0's frozen API ([#335](https://github.com/danfma/metano/issues/335)) ([538b277](https://github.com/danfma/metano/commit/538b2774ceeca8a4d9c833ceaebcb41ac4bcee66))
* **spec:** align the 011h text with the integrated 011c runtime ([#335](https://github.com/danfma/metano/issues/335)) ([1ec0b53](https://github.com/danfma/metano/commit/1ec0b5337bfe1fec5d1bfaaedd0b214dce376626))
* **spec:** align the immutable sections with the code and record the Add budget ([#335](https://github.com/danfma/metano/issues/335)) ([924b3a5](https://github.com/danfma/metano/commit/924b3a5988a6d0e91915672766b16086148866c6))
* **spec:** align US1-9 and FR-010 with the indexer update shapes ([#335](https://github.com/danfma/metano/issues/335)) ([5cb9443](https://github.com/danfma/metano/commit/5cb9443dbe4d0e7917f1fa48ce324262e1b22868))
* **spec:** amend lazy static constructor gap requirements ([#696](https://github.com/danfma/metano/issues/696)) ([8cce13d](https://github.com/danfma/metano/commit/8cce13d6f63df26a8de12a08584b1943dddd9404))
* **spec:** apply review notes to the long-as-bigint spec ([#450](https://github.com/danfma/metano/issues/450)) ([846fecc](https://github.com/danfma/metano/commit/846fecc780ed1b3e03a05786898d01b4e223d64f))
* **spec:** apply the 011f design review to the Js.Code rules ([#335](https://github.com/danfma/metano/issues/335)) ([cde9341](https://github.com/danfma/metano/commit/cde934156a6a4b94c156366237014751c3d30ee8))
* **spec:** bind the foreach receiver always and fix the checks acceptance ([#335](https://github.com/danfma/metano/issues/335)) ([1fb6686](https://github.com/danfma/metano/commit/1fb66861cd31bd69fd8d6d5eefefeb680cf546f7))
* **spec:** bring the 011a/011b feature-matrix rows up to date ([#335](https://github.com/danfma/metano/issues/335)) ([b7a2ca4](https://github.com/danfma/metano/commit/b7a2ca43e982cb83a0d9fa99825b262c7fe8d85a)), closes [#361](https://github.com/danfma/metano/issues/361)
* **spec:** cite research R1–R11 in the long-as-bigint spec ([#450](https://github.com/danfma/metano/issues/450)) ([429aaf6](https://github.com/danfma/metano/commit/429aaf6757bc84686721d67f4dacd363519a17b2))
* **spec:** clarify build follow-up contracts ([#706](https://github.com/danfma/metano/issues/706)) ([ac6164c](https://github.com/danfma/metano/commit/ac6164c963ba10fbdacd20ffef2cd35d7734f76a))
* **spec:** clarify decimal casts and narrow enum arithmetic ([#708](https://github.com/danfma/metano/issues/708)) ([4697ab1](https://github.com/danfma/metano/commit/4697ab1e7f0a61a25a0abbc078bd1fc1421924ad))
* **spec:** clarify default value text parity ([#694](https://github.com/danfma/metano/issues/694)) ([6c4275a](https://github.com/danfma/metano/commit/6c4275af68a10a037bbcd096727d16d2687aa328))
* **spec:** clarify the Js.Code argument, hole and statement rules for stage 011f ([#335](https://github.com/danfma/metano/issues/335)) ([cc520c5](https://github.com/danfma/metano/commit/cc520c5aca05bc22b5a85c27a2fd62b4856faba6))
* **spec:** correct stale spec 011 text ([#335](https://github.com/danfma/metano/issues/335)) ([18ad5fb](https://github.com/danfma/metano/commit/18ad5fb8c991e9c6f9da42d4142ed7369c231e68))
* **spec:** correct the span type, view nulls and deferral boundary of spec 011 ([#335](https://github.com/danfma/metano/issues/335)) ([d0ff0b1](https://github.com/danfma/metano/commit/d0ff0b12833678d39466c26c14a374e34d7436bc))
* **spec:** cut 3.0.0 from main instead of a release/3.0 branch ([#328](https://github.com/danfma/metano/issues/328)) ([4b824c5](https://github.com/danfma/metano/commit/4b824c533416d548b5320930666c9a8db0274fd0))
* **spec:** decide JSON reachability, type-argument sites and collection tests ([#335](https://github.com/danfma/metano/issues/335)) ([77ce833](https://github.com/danfma/metano/commit/77ce833c9dee8c0e2082b09948fb07a08633c1c9))
* **spec:** declare every conversion static and override redeclared operator helpers ([#599](https://github.com/danfma/metano/issues/599)) ([6ffec04](https://github.com/danfma/metano/commit/6ffec04fedf20145449217fc80a1fd6c7ee2909f))
* **spec:** defer the Dart mapping of spec 011 to after 3.0.0 ([#335](https://github.com/danfma/metano/issues/335)) ([97508f3](https://github.com/danfma/metano/commit/97508f3824479b941c32856c99d765d25a8c9caa))
* **spec:** define build package hardening ([#706](https://github.com/danfma/metano/issues/706)) ([d3ecd97](https://github.com/danfma/metano/commit/d3ecd97d8f56be08007369e5c5f325fcaa82b04f))
* **spec:** define narrow enum cast semantics ([#708](https://github.com/danfma/metano/issues/708)) ([5ee85ce](https://github.com/danfma/metano/commit/5ee85cef9aaba31adccdfc2a8233fc926a52513b))
* **spec:** describe the single-lookup hash core and the array-backed queue ([#335](https://github.com/danfma/metano/issues/335)) ([90b931b](https://github.com/danfma/metano/commit/90b931b90006abe2bf1055963d04af8848990212))
* **spec:** design synthesized value-equality members joining overload groups ([b6eee97](https://github.com/danfma/metano/commit/b6eee976782f25664b40ba404a641767d4c72e0b)), closes [#674](https://github.com/danfma/metano/issues/674)
* **spec:** drop goto as a foreach exit, Metano does not lower it ([#335](https://github.com/danfma/metano/issues/335)) ([87d21f5](https://github.com/danfma/metano/commit/87d21f57809cebc9a989c057d4ebedcdf38c0b8a))
* **spec:** drop the type annotation of pure static fields and record the dead-read limitation ([#335](https://github.com/danfma/metano/issues/335)) ([3373542](https://github.com/danfma/metano/commit/33735426c97b74156c722627ac319962edd65855))
* **spec:** emit 64-bit enums as bigint in spec 011 and withdraw MS0064 ([#701](https://github.com/danfma/metano/issues/701)) ([62d2d69](https://github.com/danfma/metano/commit/62d2d69132383cc55f85a3efdfbdec99d13cc821))
* **spec:** finalize the lowered foreach and its per-engine budget ([#335](https://github.com/danfma/metano/issues/335)) ([8e3eccf](https://github.com/danfma/metano/commit/8e3eccf5b529e7d6b3709ffed23dcaabd747d374))
* **spec:** fix the 011c runtime contract after the R0 review ([#335](https://github.com/danfma/metano/issues/335)) ([4c2183e](https://github.com/danfma/metano/commit/4c2183ea68a8596ac6df791223b1d7e01853c66f))
* **spec:** fold the R0 review rules and W4-11 into the 011h contract ([#335](https://github.com/danfma/metano/issues/335)) ([5058191](https://github.com/danfma/metano/commit/5058191997a55bc85b4efc57c7993b82cb74e2e4))
* **spec:** follow .NET's flags text and record the box brand ([#335](https://github.com/danfma/metano/issues/335)) ([70e6fcc](https://github.com/danfma/metano/commit/70e6fcc011ffd9745e80887b7a5341cf965c482a))
* **spec:** freeze 011d RuntimeType create/default contract and align 010 to 3.1 ([#335](https://github.com/danfma/metano/issues/335)) ([744a0f4](https://github.com/danfma/metano/commit/744a0f4bcd44e733a7355d5bf241b1b70a364f05))
* **spec:** freeze the 011h runtime API and its dependencies on 011c ([#335](https://github.com/danfma/metano/issues/335)) ([5d32452](https://github.com/danfma/metano/commit/5d32452664363922ad7f805be46a61d095f09bf4))
* **spec:** freeze the stage 011c runtime collections API ([#335](https://github.com/danfma/metano/issues/335)) ([3bd2e46](https://github.com/danfma/metano/commit/3bd2e46bc92244252b5154cb244c3aebcd2bcdc8))
* **spec:** gate FR-080 on one decimal target fact and cover the decimal stores ([#599](https://github.com/danfma/metano/issues/599)) ([1b4d8ce](https://github.com/danfma/metano/commit/1b4d8ce0d7d2a8d40311a671708adfd1500c722a))
* **spec:** give the immutable builders their own version and index checks ([#335](https://github.com/danfma/metano/issues/335)) ([9e677db](https://github.com/danfma/metano/commit/9e677dbc65789f1ab208f3e47791dfeebc106b7a))
* specify caller argument expressions and the guard and identity rules ([#651](https://github.com/danfma/metano/issues/651)) ([b4249b8](https://github.com/danfma/metano/commit/b4249b8c7ac4c1c5069789c09faf05e8e700d040))
* specify numeric format strings and interpolation clauses as FR-051 ([#323](https://github.com/danfma/metano/issues/323)) ([e9b5b90](https://github.com/danfma/metano/commit/e9b5b90897974c9856c143aa19bed9ea40347f13))
* specify overload factories, selector symbols and direct call sites ([#25](https://github.com/danfma/metano/issues/25)) ([b47f1d4](https://github.com/danfma/metano/commit/b47f1d4b05642d13c4e848a5ffc3fc2d07c0205a))
* **spec:** keep the core char literal fold to double and float ([#501](https://github.com/danfma/metano/issues/501)) ([577d0ab](https://github.com/danfma/metano/commit/577d0ab9fe4ed7128f0b6f228797cc26480fc71f))
* **spec:** keep the indexer tuple swap at MS0001 in 011c ([#335](https://github.com/danfma/metano/issues/335)) ([4e6939c](https://github.com/danfma/metano/commit/4e6939cc31f20753957ce14aec06361b4c125515))
* **spec:** make ImmutableArray a sibling and specify the 011h class literals ([#335](https://github.com/danfma/metano/issues/335)) ([ea97f97](https://github.com/danfma/metano/commit/ea97f970816856b33b51cfb8436f24b25d2a6350))
* **spec:** make the 3.0.0 gate 'no namespace IIFEs' and keep [#361](https://github.com/danfma/metano/issues/361) as a refinement ([#335](https://github.com/danfma/metano/issues/335)) ([c3fb7f6](https://github.com/danfma/metano/commit/c3fb7f6e6d15672900f53501612f30be1ebf3da8))
* **spec:** narrow the 3.0 collections and make array interop explicit ([#335](https://github.com/danfma/metano/issues/335)) ([b402965](https://github.com/danfma/metano/commit/b402965e475b470a8f67bc2be5d8635974742841))
* **spec:** order the wave 3.0 baseline requirements by number ([bace03c](https://github.com/danfma/metano/commit/bace03c1fb4a6307a839a4b379dead0d8a8b1882))
* **spec:** pin Dart grouping of user operators and the conversion claim scope ([#599](https://github.com/danfma/metano/issues/599)) ([eb870f2](https://github.com/danfma/metano/commit/eb870f23f9e3bf27ae60cfc9ef81fa775761e3e4)), closes [#600](https://github.com/danfma/metano/issues/600)
* **spec:** pin ImmutableList.copyTo's errors to .NET's ([#335](https://github.com/danfma/metano/issues/335)) ([148c9f7](https://github.com/danfma/metano/commit/148c9f7fc8c89591f8c1f42af2819e72eb6e0922))
* **spec:** pin ReadOnlyList and ConcurrentDictionary to the code ([#335](https://github.com/danfma/metano/issues/335)) ([9d9be3e](https://github.com/danfma/metano/commit/9d9be3e64855d92081fe69f8bbd7fec157870f59))
* **spec:** pin the 011c compiler IR nodes and align the indexer shapes ([#335](https://github.com/danfma/metano/issues/335)) ([8b34e9f](https://github.com/danfma/metano/commit/8b34e9f7fb0be448b14ab2f5cb8a28a23f666c73))
* **spec:** pin the 011h compiler-half emission and ImmutableArray ([#335](https://github.com/danfma/metano/issues/335)) ([23819d3](https://github.com/danfma/metano/commit/23819d399fded3057646ff71d3d5df2a799253f0))
* **spec:** pin the indexer compound-assignment shapes in the 011c contract ([#335](https://github.com/danfma/metano/issues/335)) ([02204fd](https://github.com/danfma/metano/commit/02204fdba39b18c4c269ff21286f39918d0b0208))
* **spec:** pin where the build parts run and the collision rule ([#328](https://github.com/danfma/metano/issues/328)) ([b6d3298](https://github.com/danfma/metano/commit/b6d3298029c0789296b31fd78db371d63873f40f))
* **spec:** preserve written package-root ownership ([#706](https://github.com/danfma/metano/issues/706)) ([26b5f3f](https://github.com/danfma/metano/commit/26b5f3f0e58af0a48879ecb3a233fdc79bc9a74e))
* **spec:** pure-annotate static state for the golden bundle check ([#335](https://github.com/danfma/metano/issues/335)) ([5e3d5f2](https://github.com/danfma/metano/commit/5e3d5f2c2b25c4afc35b560fa18af4fd83513ac7))
* **spec:** raise the descriptor budget of NFR-008 to 1.7 KB ([#335](https://github.com/danfma/metano/issues/335)) ([ceb539a](https://github.com/danfma/metano/commit/ceb539a56b08b2d7f58b263949e12d16d8a51398))
* **spec:** read decimals with their exact digits ([#457](https://github.com/danfma/metano/issues/457)) ([68e52bf](https://github.com/danfma/metano/commit/68e52bf72cc194b0512c14fdc1f75b41ee932e9f))
* **spec:** record how the user operator and conversion use sites landed ([#599](https://github.com/danfma/metano/issues/599)) ([a5329fe](https://github.com/danfma/metano/commit/a5329fe9b12c9e48dc266288571ae102248400c1))
* **spec:** record that InlineWrapper values stay raw at boxing conversions ([#335](https://github.com/danfma/metano/issues/335)) ([ef8e22c](https://github.com/danfma/metano/commit/ef8e22c5e86dcc76a0e26966a248256168e7d608))
* **spec:** record the 011a decisions on budgets, sideEffects and allowlists ([#335](https://github.com/danfma/metano/issues/335)) ([d405bf7](https://github.com/danfma/metano/commit/d405bf7e83024dcde57cd607b8a02aa464a64a14)), closes [#651](https://github.com/danfma/metano/issues/651)
* **spec:** record the 011b NFR-010, FR-048 and FR-049 amendments ([#335](https://github.com/danfma/metano/issues/335)) ([7848c94](https://github.com/danfma/metano/commit/7848c94cae29c2ee4183e63355fe57ae5593a7d3))
* **spec:** record the 011e dynamic probe and lowering design ([#335](https://github.com/danfma/metano/issues/335)) ([873db0c](https://github.com/danfma/metano/commit/873db0ce88a6a92eff8e48f428fc59cc3029eeca))
* **spec:** record the AsDynamic() member access and MS0057 ([#335](https://github.com/danfma/metano/issues/335)) ([7f5b6ba](https://github.com/danfma/metano/commit/7f5b6ba2a4a4ae3edf73749651321d42f866ac3a))
* **spec:** record the corrections the code forces on stage 011b ([#335](https://github.com/danfma/metano/issues/335)) ([3d3b057](https://github.com/danfma/metano/commit/3d3b0575bdc06438b62b96e0d24cf179b2a83b37))
* **spec:** record the enum descriptor's underlying and ordinals and enumFromRaw's parity rules ([#335](https://github.com/danfma/metano/issues/335)) ([bc9eb36](https://github.com/danfma/metano/commit/bc9eb36b5c86c91b188e501a7c7cc6aaa9fae598))
* **spec:** record the getter shape of hoisted nested types and the shapes that keep a namespace ([#335](https://github.com/danfma/metano/issues/335)) ([91f4dc4](https://github.com/danfma/metano/commit/91f4dc4a7baeed6d0a32d32aab491d4f25fcc3aa))
* **spec:** record the implemented value-equality join details ([#674](https://github.com/danfma/metano/issues/674)) ([7a2981b](https://github.com/danfma/metano/commit/7a2981bc8550fa6390ed58af609f982a1ea59dfe))
* **spec:** record the maintainer's 011b decisions and the stage design ([#335](https://github.com/danfma/metano/issues/335)) ([c4985c5](https://github.com/danfma/metano/commit/c4985c5bce0c36ccc694207dd517391e3402b6d4))
* **spec:** record the maintainer's 011e dynamic decisions ([#335](https://github.com/danfma/metano/issues/335)) ([ce5e9a6](https://github.com/danfma/metano/commit/ce5e9a6930228f64020afe345814595aacf44410))
* **spec:** record the maintainer's answers to the long-as-bigint open questions ([#450](https://github.com/danfma/metano/issues/450)) ([0ff2f7e](https://github.com/danfma/metano/commit/0ff2f7ed3b98f6040d44ec943b25f395d44e55de))
* **spec:** record the nested descriptor getters and the static-side limit of hidden nested types ([#335](https://github.com/danfma/metano/issues/335)) ([f0400d5](https://github.com/danfma/metano/commit/f0400d5c9440e705b02ea0cfbbf58d8f928932fb))
* **spec:** record the numeric enum assertions of FR-044 ([#335](https://github.com/danfma/metano/issues/335)) ([513071a](https://github.com/danfma/metano/commit/513071a993422567bd9f34e0c619978cada9f150))
* **spec:** record the remaining enum assertions and the 0.65 KB budget everywhere ([#335](https://github.com/danfma/metano/issues/335)) ([dd9cb5e](https://github.com/danfma/metano/commit/dd9cb5e978f2c6b86f3da05c5635a1bc054c14e0))
* **spec:** record the review notes on 64-bit enums ([#701](https://github.com/danfma/metano/issues/701)) ([61b2f2a](https://github.com/danfma/metano/commit/61b2f2a00fae473116ca5f428d7c7402283e6753))
* **spec:** record the round-10 explicit IEquatable limits ([#674](https://github.com/danfma/metano/issues/674)) ([cc85dc8](https://github.com/danfma/metano/commit/cc85dc887a3248ca871dae92674885c3d3912db0))
* **spec:** record the round-11 diagnostics ([#674](https://github.com/danfma/metano/issues/674)) ([8fdb262](https://github.com/danfma/metano/commit/8fdb262e2f3112b3ac73cd6f05be4c3d6a43299d))
* **spec:** record the round-7 value-equality rules ([#674](https://github.com/danfma/metano/issues/674)) ([a76330d](https://github.com/danfma/metano/commit/a76330d23f977c18915d1f4e1b6cf2732e45072c))
* **spec:** record the round-8 value-equality rules ([#674](https://github.com/danfma/metano/issues/674)) ([0ebf340](https://github.com/danfma/metano/commit/0ebf340b370a2e2281f35a40e15aa554b421b789))
* **spec:** record the round-9 explicit IEquatable and diagnostic rules ([#674](https://github.com/danfma/metano/issues/674)) ([567434c](https://github.com/danfma/metano/commit/567434c6e540e5a71405c51436802ef3ab7e8455))
* **spec:** record the runtime rewrites and the pure Decimal of stage 011a ([#335](https://github.com/danfma/metano/issues/335)) ([a933d63](https://github.com/danfma/metano/commit/a933d63babd916b5bc117f7de4fd0966d71d95d3)), closes [#361](https://github.com/danfma/metano/issues/361)
* **spec:** record the text and unboxed slots of boxed values ([#335](https://github.com/danfma/metano/issues/335)) ([7162c69](https://github.com/danfma/metano/commit/7162c69a8fee6d9c485bbccf4a6cce0246611c4d))
* **spec:** reject primitives in the asList list-interface cast ([#335](https://github.com/danfma/metano/issues/335)) ([c9b9364](https://github.com/danfma/metano/commit/c9b9364bd002a818ed228ee491d0e8ff30d9252d))
* **spec:** replace the 011c legacy element forms by a native-collections capability ([#335](https://github.com/danfma/metano/issues/335)) ([1d8f62e](https://github.com/danfma/metano/commit/1d8f62ef0776410cbf6017b4108fef9bb9c874af))
* **spec:** report the type initializer name as .NET 10 does ([#681](https://github.com/danfma/metano/issues/681)) ([6bd9360](https://github.com/danfma/metano/commit/6bd9360f1df2e7e558325186f95c46af542b0e82))
* **spec:** require a box for enum tests on object and record DisableBoxing ([#335](https://github.com/danfma/metano/issues/335)) ([6415289](https://github.com/danfma/metano/commit/6415289d28641a88f2ad98972d2cb1f51f7010a3))
* **spec:** require reference-conversion covariance, concrete type arguments and LINQ slots ([#335](https://github.com/danfma/metano/issues/335)) ([5b2722e](https://github.com/danfma/metano/commit/5b2722e5d58591fde0fd67c038befccff6cd150d))
* **spec:** revise the char code unit design after review ([#501](https://github.com/danfma/metano/issues/501)) ([592a915](https://github.com/danfma/metano/commit/592a915a03a78eff88abe474dfd60db61b3d60dc))
* **spec:** revise the operator and conversion design after review ([#599](https://github.com/danfma/metano/issues/599)) ([ef2dcfc](https://github.com/danfma/metano/commit/ef2dcfc05f1e3f66bbbce3ad849924fe89bfd382)), closes [#600](https://github.com/danfma/metano/issues/600)
* **spec:** revise the value-equality join design after review ([#674](https://github.com/danfma/metano/issues/674)) ([bfac98d](https://github.com/danfma/metano/commit/bfac98dbbd876d203b97c9012c83141ade025316))
* **spec:** run static constructors lazily at first use ([#681](https://github.com/danfma/metano/issues/681)) ([f947624](https://github.com/danfma/metano/commit/f947624502b73f24ed27972036769de0f4a32d1f))
* **spec:** scope the int and uint wrap to TypeScript and record its benchmark ([#639](https://github.com/danfma/metano/issues/639)) ([33c6610](https://github.com/danfma/metano/commit/33c661048d351c42fb7cb4a144844a8d152680f7))
* **spec:** set the boxed-enum and class descriptor budgets of NFR-008 ([#335](https://github.com/danfma/metano/issues/335)) ([2881d20](https://github.com/danfma/metano/commit/2881d20b1b7f6d99ffc7698790edc3d5aa2976fd))
* **spec:** set the boxed-enum budget to 490 B for exact 64-bit flags ([#335](https://github.com/danfma/metano/issues/335)) ([b4e2d1f](https://github.com/danfma/metano/commit/b4e2d1fc49322d42bbb4a16aa390d35f5fe25d35))
* **spec:** settle the 011c checks text, budgets and divergences ([#335](https://github.com/danfma/metano/issues/335)) ([b3f2073](https://github.com/danfma/metano/commit/b3f2073ebe55eace8d2be9768fa49607d4e346f9))
* **spec:** settle the foreach lowering, checks opt-out and collection shapes ([#335](https://github.com/danfma/metano/issues/335)) ([4a7249c](https://github.com/danfma/metano/commit/4a7249c47e145ad5d54b924d421be2dcd97ee984))
* **spec:** settle the lazy static constructor barrel and struct rules ([#681](https://github.com/danfma/metano/issues/681)) ([040171a](https://github.com/danfma/metano/commit/040171a445fb62dc4a4ac836168b8f6177a60509))
* **spec:** settle the lazy static constructor review findings ([#681](https://github.com/danfma/metano/issues/681)) ([a5c846f](https://github.com/danfma/metano/commit/a5c846fe1144ee71c850d40d56c9563fd3765eec))
* **spec:** settle the lazy struct prologue and slot name clashes ([#681](https://github.com/danfma/metano/issues/681)) ([a49fa0e](https://github.com/danfma/metano/commit/a49fa0e8b4ee1fb4924185490097d7c2c01c3689))
* **spec:** ship every collection in 3.0 and budget the absolute overhead ([#335](https://github.com/danfma/metano/issues/335)) ([1a0a27d](https://github.com/danfma/metano/commit/1a0a27d1f78847cfb1dc8f782d9045035aaa8efa))
* **spec:** specify long and ulong as native bigint ([#450](https://github.com/danfma/metano/issues/450)) ([d9b73e1](https://github.com/danfma/metano/commit/d9b73e10ec353056dccd47cb34155fbcb966af16))
* **spec:** specify the 011c legacy forms and the C0 review gaps ([#335](https://github.com/danfma/metano/issues/335)) ([03d1027](https://github.com/danfma/metano/commit/03d10273cc86f4c9cdada08aa3f7b44b1ff1e93c))
* **spec:** specify the per-target MSBuild packages ([#328](https://github.com/danfma/metano/issues/328)) ([5b7ec08](https://github.com/danfma/metano/commit/5b7ec08e5a024364ee0e9cfea1bfe4e019242d52))
* **spec:** specify the wrap of int and uint arithmetic in the default context ([#639](https://github.com/danfma/metano/issues/639)) ([26ec034](https://github.com/danfma/metano/commit/26ec034f6bbf77cf427e498c702925bc422f2c39))
* **spec:** specify user-defined operators and conversions at their use sites ([#599](https://github.com/danfma/metano/issues/599)) ([1f9e123](https://github.com/danfma/metano/commit/1f9e1234023cfb05721998ededb89a77da285f8f)), closes [#600](https://github.com/danfma/metano/issues/600)
* **spec:** split boxing off stage 011b's B2 into B3 ([#335](https://github.com/danfma/metano/issues/335)) ([80e9f90](https://github.com/danfma/metano/commit/80e9f9022b4a9517204cf0fed447c2eadd0038fb))
* **spec:** state that a conversion's overload suffix is its name candidate ([#600](https://github.com/danfma/metano/issues/600)) ([7f753b5](https://github.com/danfma/metano/commit/7f753b53700899d86cd9cfe98a64746530f566cb))
* **spec:** state the immutable classes' same-instance returns as .NET's ([#335](https://github.com/danfma/metano/issues/335)) ([d171615](https://github.com/danfma/metano/commit/d17161544c90ff8af10f715d8fcd016f8ba35472))
* **spec:** tighten the int and uint wrap requirements after review ([#639](https://github.com/danfma/metano/issues/639)) ([ff92158](https://github.com/danfma/metano/commit/ff9215884c782d46a2b611c5d804c9ebfe0a3136)), closes [#501](https://github.com/danfma/metano/issues/501)
* **spec:** write decimals with their exact digits ([#458](https://github.com/danfma/metano/issues/458)) ([a254c16](https://github.com/danfma/metano/commit/a254c16e4621080e6e01e871856c42583d499106))
* state the guard kinds, message formatting and caller-default rules ([#651](https://github.com/danfma/metano/issues/651)) ([b25f1e3](https://github.com/danfma/metano/commit/b25f1e37f0f43164ba3829308199f8e04797f566))
* state when the JSON type-discriminator tag is required ([#268](https://github.com/danfma/metano/issues/268)) ([5614209](https://github.com/danfma/metano/commit/5614209a79be8f151fc0dac78fed3fbf8d284956))
* state which collections compare records and TimeSpans by value ([#651](https://github.com/danfma/metano/issues/651)) ([89ffb7e](https://github.com/danfma/metano/commit/89ffb7e4fcf8983ffa51792f72b44fa47db7bd57))
* state why the runtime barrel reads decimals structurally ([7528acd](https://github.com/danfma/metano/commit/7528acd017eed9dad4c711a0f9f375c10ab6b1c9)), closes [#465](https://github.com/danfma/metano/issues/465)
* tighten the NFR-004 evaluation-order exception wording ([#534](https://github.com/danfma/metano/issues/534)) ([07af508](https://github.com/danfma/metano/commit/07af50801a5b9bc11ebdb1a248b1db75763fb635))

### 💄 Style

* print consecutive class fields without blank lines ([#682](https://github.com/danfma/metano/issues/682)) ([093519d](https://github.com/danfma/metano/commit/093519dad9a785c8eec2157721a53726ad17ff14))

## Unreleased (3.0.0 migration notes)

Pre-release notes for the 3.0.0 breaking changes that are already merged;
the release regenerates the released sections, and these notes carry forward
the migration list.

### Tree-shakable generated code (spec 011 FR-040, FR-043, FR-044, #335)

- A `[Branded]` / `[InlineWrapper]` companion is no longer a TypeScript `namespace` (an IIFE every bundler keeps): its members are module-level functions and the companion is one pure object literal of them, `export const Money = { create, fromValue } as const;` beside `export type Money`. Call sites (`Money.create(x)`) and imports are unchanged; hand-written TypeScript that merged declarations into the companion namespace must use the object instead.
- A nested type is a module-level class (`class Owner$Maker`) exposed through a static getter of its owner (`static get Maker() { return Owner$Maker; }`), and the type `Owner.Maker` is kept by an erased `declare namespace`. `Owner.Maker` keeps working as a value and as a type; the owner's own file names `Owner$Maker` directly. Nested enums, interfaces, delegates and generic and nested-of-nested types follow the same shape; a nested type now loads before an owner whose static initializer constructs it. A nested enum's or interface's runtime type descriptor is reached through its owner too (`Owner.Kind$runtimeType`), so it is dropped from a bundle only while the owner is unused. A nested type hidden with `new` must extend the type it hides: otherwise the derived class fails to type-check (TS2417).
- A static initializer that calls a companion declared later in the same file (`static readonly Default = Money.create(0)` above the `Money` companion) now throws a `ReferenceError` at load, where it threw a `TypeError` before.
- The runtime `UUID` and `ImmutableCollection` take the companion shape (`UUID.newUuid()` is unchanged).
- A numeric enum is an `as const` object plus a type alias instead of a TS `enum`: the closed union of its values, or for a `[Flags]` enum the brand `number & { readonly __enum?: "E" }`; reverse lookups (`E[0]`) no longer exist.
- Static state is annotated `/* @__PURE__ */` (JSON-context defaults, static-constructor slots, overload tokens, static field initializers, side-effect-free module state), so a bundle drops a type nothing uses; a pure-annotated static field asserts its type (`= /* @__PURE__ */ new Ctx() as Ctx`) so tsgo and Biome keep the annotation.
- `metano-runtime` evaluates nothing a bundler must keep at load: a side-effect-only import of any of its modules, the root included, bundles to 0 bytes under bun, esbuild and Rollup, and so does every golden of the test suite (CI gates both).

### Runtime type questions (spec 011 stage 011b, #335)

- The strict union guard registry is removed from the `metano-runtime` `system/json` exports (`UnionGuardRegistry`, `registerUnionGuard`, `getUnionGuard`). A `[StrictUnionGuard]` base's `isT` / `assertT` now live in `<base-file>.guard.ts` (`shape.guard.ts`), re-exported by the barrel; hand-written code that imported `isShape` from `./shape` imports it from `./shape.guard` (or the barrel), and code that registered guards by hand drops the call.
- A `[PlainObject]` test (`is`, `as`, patterns, dispatch) checks its shape through its synthesized guard, with or without `[GenerateGuard]` (2.x reported MS0001 without it); a cast checks it through `castTo(o, Dto$runtimeType)`. The test is structural: MS0047 warns when another plain object would pass it. An `[EmitPackage]` library declares the guard and the `PlainObjectType` descriptor of every public plain object.
- `Enum.Parse`, `Enum.ToObject` and `Enum.IsDefined` follow .NET through `enumFromRaw` / `enumIsDefined`: flag lists, numeric strings (only as the whole text), `ignoreCase`, the underlying type's width and range (`OverflowException`), and `ArgumentException` for an unknown name. 2.x's `Enum.Parse<T>` indexed the enum object by name.
- A test of a `T[]` whose element is not `object` warns MS0046 (the element is erased); MS0005 now reports only cycles of imports a module evaluates, never one through an `import type`.
- An interface test is nominal: `o is IFoo`, an interface pattern or dispatch arm and an interface cast check the descriptor's `implementsInterface`, which matches a class that declares (or inherits) the interface and the interface's `[PlainObject]` implementers. 2.x called the `[GenerateGuard]` guard of the interface, so a hand-written object literal of the right shape no longer passes `is IFoo`: construct a class that implements the interface, or declare the shape as a `[PlainObject]` that implements it.
- An interface cast `(IFoo)o`, like a downcast or an unboxing cast, is checked with `castTo(o, IFoo$runtimeType)` and throws `InvalidCastException` (`Unable to cast object of type 'A' to type 'B'.`) where 2.x emitted the bare value. A cast the descriptors cannot verify (a non-`object` array element, a delegate, an open `T`) stays an assertion and warns `MS0055`; `x.UnsafeCast<T>()` is the warning-free spelling. A test the target cannot answer (a delegate, a `[PlainObject]` with no possible guard, a BCL exception without a runtime class) is the error `MS0045`.
- Boxing: an enum with a descriptor that undergoes a C# boxing conversion (`object o = Color.Red`, an `object` argument, a `ValueType` / `Enum` slot) is a `Boxed` value at the TypeScript boundary, `box(Color.Red, Color$runtimeType)`, so `o.GetType()`, `o.ToString()` (`"Red"`) and `o.Equals(Color.Red)` answer as in .NET. Hand-written TypeScript that receives such an `object` gets the box (its `valueOf()` and `toJSON()` return the raw value) and must `unbox` it; `[Import]` / `[Emit]` arguments, `Js.Code` holes and `AsDynamic()` unbox it for you. `List<Color>`, `T` = `Color`, interface conversions, enums without a descriptor and object-typed BCL collection slots stay raw. Until stage 011c, a test of an enum on an `object` accepts a raw value in the enum's range too (`object n = 7; n is Color` is `true`). `[assembly: DisableBoxing]` keeps every value raw, and `MS0058` warns where a type question may then meet a raw enum or wrapper.

### 64-bit enums as `bigint` (spec 011 FR-044 as amended, #701)

- An enum over `long` / `ulong` emits exact `bigint` members (`High: 1099511627776n`, `Max: 18446744073709551615n`), its `[Flags]` brand is `bigint & { readonly __enum?: "E" }`, and its operators and conversions lower as on the underlying `long` / `ulong` (`|` keeps all 64 bits, `e + 1` wraps through `BigInt.asIntN(64, …)`, `(int)e` is `Number(BigInt.asIntN(32, e))`, `(long)e` is `e`). Hand-written TypeScript that reads such a value must use `bigint` (`Wide.High === 1099511627776n`); mixing it with a `number` throws `TypeError`. Its descriptor tests `isInt64` / `isUInt64`, `Enum.Parse` / `ToObject` return a `bigint`, a boxed 64-bit `[Flags]` value prints its exact member names, and JSON writes and reads its exact digits. `MS0064` is no longer reported. Enums of 32 bits or fewer are unchanged.

### ⚠ Collections carry type arguments, JSON links descriptors (spec 011 FR-008, FR-028, #335)

- `List<T>`, `Dictionary<K, V>`, `HashSet<T>`, `Queue<T>` and `Stack<T>` are `metano-runtime` classes, not native arrays or `Map`s. JavaScript code that read a generated list as an array (`items[0]`, `items.length`, `toHaveLength`, `structuredClone`, spreading into `JSON.stringify`) must use the class (`items.get(0)`, `items.count`) or an explicit copy (`items.toArray()`) or view (`items.asJsArray()`); a runtime collection serializes to JSON as the array or object System.Text.Json writes.
- A collection test now answers through the type arguments. `o is List<int>`, `o is IList<int>`, `o is Dictionary<string, int>`, patterns and `as` render `isType(o, listType(Int32Type))` and friends instead of the erased `instanceof Dictionary` or `MS0001`. `Dictionary<string, string>` is no longer a `Dictionary<string, int>`; a covariant test (`IReadOnlyList<object>`) needs a reference conversion, so a `List<int>` is not an `IReadOnlyList<object>`. The slot costs nothing where the compilation asks no such question.
- A test against a collection interface that a class of the project (or of a referenced library) implements reports `MS0001` and throws at run time: such a class has no collection descriptor, and the answer `false` would be silent. A class deriving from a runtime collection (`class IntList : List<int>`) is not affected.
- Every class a `[JsonSerializable]` context constructs now emits its `$runtimeType` getter (a small data literal per class) and its spec links it (`runtimeType: () => Item.$runtimeType`). A project with large JSON contexts grows by that many literals; nothing reads the link yet.
- `copyRecordWith` (the `with` expression) keeps the non-enumerable `$typeArguments$<Class>` slots. `toList()`, `toDictionary()` and `toHashSet()` take a trailing optional `typeArguments`.

### ⚠ `Solid.For` takes a `JsArray<T>` (spec 011 stage 011c, #335)

- `Solid.For` (`bindings/Metano.TypeScript.SolidJs`) now takes `JsArray<T>` instead of `IReadOnlyList<T>`, because Solid's `<For each>` needs a native array and a `List<T>` is now a runtime collection. Pass `list.AsJsArray()` (a zero-copy view) or `list.ToJsArray()` / `JsArray.From(...)` (a copy).

### `dynamic` (spec 011 FR-030, #335)

- Operations on a `dynamic` receiver keep their C# member names verbatim (`d.AppName`, `d.Run()`), where 2.x camelCased them (`d.appName`); `ToString` / `GetHashCode` / `Equals` / `GetType` keep the `object` lowering. Type arguments of a dynamic generic call are dropped.
- Explicit numeric casts of a `dynamic` value convert it at run time through `metano-runtime` helpers (`numberFromDynamic`, `bigintFromDynamic`, `charFromDynamic`, `decimalSourceFromDynamic`), which throw `InvalidCastException` for `null` or a non-numeric value; 2.x emitted the bare value. A cast to a class is checked with `castTo` as from `object`.
- A call of a typed receiver with a `dynamic` argument binds to its single candidate (with its mapping, qualifier and name) or to the overload group's runtime dispatcher; 2.x emitted an unmapped, sometimes unqualified call (`Console.writeLine(d)`, `sOv(d)`).
- Operators with a `dynamic` operand are plain JavaScript operators (`d + 1L` adds `1`, `x == d` on a `double` is `===`); a compound assignment to a typed target still converts the result back to the target's type (`i += d` wraps to 32 bits, `c += d` stores a code unit).
- An explicitly typed `dynamic` local is annotated `: any`.
- New error `MS0053` (TypeScript) for what cannot pass through (initializers on a late-bound `new`, named or `ref` arguments on a dynamic call, user-defined operators and conversions bound at run time, `Console.WriteLine(d)`-style calls over several candidates). See `docs/runtime-types.md` § dynamic.

### Member access on `AsDynamic()` (spec 011 FR-036, #335)

- `x.AsDynamic().Member`, `.Member()`, `?.Member`, `[i]` and their assignments, compound assignments and `++` are now `dynamic` accesses with verbatim names (`(x as any).Member`), where they reported the interim `MS0001`. Dart keeps the `MS0001` until after 3.0.0.
- New warning `MS0057` when the static type of `x` emits `Member` under another name (`Total` is `total`, or a `[Name]` rename), since the verbatim access reads `undefined`.

### LINQ aggregates and set operators (spec FR-056 to FR-058)

- `Min` / `Max` / `MinBy` / `MaxBy` over empty or nullable sequences, and `Sum` / `Average` / `Min` / `Max` over `decimal`, `string` and other non-`number` elements, now match .NET (an empty `Max()` throws instead of `-Infinity`; `[null, 4].Min()` is `4`; `decimal` sums are decimal.js sums). Strings order by code unit, not by culture (#618, #657).
- `Union`, `Intersect`, `Except` and the static call form `Enumerable.Where(xs, p)` lower to the pipe form; the legacy `Enumerable.from(...)` mappings are gone (#657, #619).
- A lambda parameter of type `decimal` is annotated `Decimal`, no longer `number`.

### `char` as a UTF-16 code unit (spec FR-071 to FR-073, #501)

- A `char` read as a number now reads its code unit: `int i = c`, `(int)c`, `c + 1`, `c - 'a'`, `c < n`, `l << c`, `(byte)c`, `decimal d = c`, an `M(int)` / `M(string)` overload argument, `foreach (int x in str)` and `[.. str]` into a numeric collection all print `c.charCodeAt(0)` where they printed the string (and so concatenated or gave `NaN`). A `char` literal read as a number folds to its code.
- A `char` made of a number (`(char)n`, `(char)(c + 1)`) and `c++`, `c--`, `c += (char)2` store back through `String.fromCharCode(... & 0xFFFF)`; a checked context throws `OverflowException`. Text positions (`"x" + c`, interpolation, `ToString`, `char` vs `char` comparison, `switch` on a `char`) are unchanged.
- An unpaired UTF-16 surrogate in a string or `char` literal prints as a `\uXXXX` escape (TypeScript and Dart; `{"\ud83d"}` in JSX), where the CLI aborted with `EncoderFallbackException`; a write failure now reports `MS0001` naming the file.
- Dart output does not change; char arithmetic in Dart remains a documented gap.

### Static constructors run lazily, at first use (spec FR-066, #681)

- A type that declares a static constructor no longer runs it in a class `static { }` block at load. A `static readonly #$init = typeInitializer("Name", () => { … })` guard runs the static field initializers and then the body, once, right before the first instance creation or static member access, as .NET does. A base class whose static constructor constructs a derived class now loads.
- Its static fields and auto-properties become `#name$` slots behind `static get` / `static set` accessors that run the guard. A `static readonly` member the static constructor writes keeps a `private` setter (2.x declared it mutable and public). Reference slots start at `null`.
- A failing static constructor throws a `TypeInitializationException` (new runtime class, `catch` tests it) wrapping the original, and every later access rethrows it.
- Types without a static constructor keep their eager static field initializers.
- A struct with a static constructor runs it, then its instance field and auto-property initializers, in every declared constructor, also one called with an empty `params` array; its implicit default value runs neither.
- A static member whose TypeScript name equals a slot's name (a private field `count` beside a property `Count`) is an `MS0001` error asking for a `[Name]`.
- The generated barrel lists a derived module before the base module whose static constructor constructs it, and `[EmitInFile]` prints a base class before a class in the same file that extends it.

### ⚠ `int` / `uint` arithmetic wraps in the default context (spec FR-074 to FR-076, #639)

- In an unchecked context, `int` / `uint` `+`, `-`, `*`, unary `-` and the stores of `++`, `--`, `+=`, `-=`, `*=` are reduced modulo 2^32 as .NET does, with native operators: `(a + b) | 0`, `(u - v) >>> 0`, `Math.imul(a, b)`, `i = (i + 1) | 0`. `int.MaxValue + 1` is `int.MinValue` (it was `2147483648`). This closes, for TypeScript, the known gap listed under the integers of 32 bits or fewer below: an unchecked result read by checked code is in range, and `(int)(i + j)` reads the wrapped value.
- No reduction where C# proves the value fits (operand ranges, a `char` operand, array and `string` `Length`, the `Count` of the BCL collections that own their storage, the step of a bounded `for` counter, which keeps `i++`), in either context; a JavaScript consumer that reduces modulo 2^32 itself (`&`, `|`, `^`, `~`, shifts, `Math.imul`, another wrap, an unchecked narrowing) drops its operand's trailing `| 0`.
- `counts[key]++` and `counts[key] += n` on a `Dictionary<_, int>` now report an `MS0001` error in the default context (they emitted invalid `counts.get(key)++`, which `tsc` rejected, so the build still fails); the checked and narrow-type forms keep their `MS0001` warning.
- Generated output changes wherever such an operation can leave the range; an accumulator that overflows on most iterations is about 10 times slower on Node than the asm.js form (benchmark in spec FR-076). Dart output does not change: its unchecked `int` / `uint` arithmetic keeps the 64-bit result (deferred to after v3).

### Integers read as `decimal`, and `decimal` stores (baseline FR-080, #476)

- An `sbyte`, `byte`, `short`, `ushort`, `int` or `uint` read as a `decimal` (an assignment or initializer, an argument, a `return`, an operand of `+`, `<`, `==`, ..., a collection element, a conditional branch, the left operand of `??`, the cast `(decimal)i`) is now `new Decimal(i + 0)` (the `+ 0` turns a JS `-0` into `0`), lifted `n == null ? null : new Decimal(n + 0)`. It printed the `number`, which failed `tsc` (`TS2322`) and threw `TypeError` at the first `Decimal` method call.
- `d += x`, `-=`, `*=`, `/=`, `%=` and `d++` / `--d` on a `decimal` store the `Decimal` method call (`d = d.plus(new Decimal(x))`), evaluating the target once; the native operators concatenated strings (`a += d`) or stored a `number` (`a++`).
- Dart output does not change.

### ⚠ 64-bit integers become `bigint` (spec 012)

- `long` / `ulong` (and `nint` / `nuint`) map to TypeScript `bigint` instead
  of `number`; hand-written TS that passes `number`s fails `tsc` (pass `5n` /
  `BigInt(n)`, convert with `Number(x)`). TypeScript `target` ES2020+ is
  required for `bigint` literals. It is the only mapping: the compiler has no
  option that keeps the 2.x `number` output, and the first build with 3.0
  discards the incremental cache of a 2.x build.
- Overflow now wraps (or throws under `checked`) exactly where C# does;
  `/` by zero throws `DivideByZeroException` for `long` too.
- JSON: 64-bit values serialize through the generated context as exact
  digits (`rawJSON` leaves in the tree); plain `JSON.stringify` on a
  transpiled object with a 64-bit field throws. A tree holding a `number`
  beyond the safe integers throws and points at `deserializeText`, which
  reads every 64-bit value from its exact token (`1.0` and `1e3` throw, as
  .NET throws); 64-bit dictionary keys read back as `bigint` keys.
- Runtime helpers that keep their name and change meaning: `isInt64` /
  `isUInt64` are `(value: unknown) => value is bigint` over the whole `long`
  / `ulong` range (2.x: a safe-integer `number`), so hand-written TS that
  calls them with a `number` now gets `false`; `tryParseInt64` returns
  `[found, bigint]` and accepts an optional `NumberStyles` value (2.x: a
  `number`). `hashInt64` is the .NET word fold every `bigint` hash goes
  through — `BigInteger` hash values computed in 2.x no longer match. The
  pre-release names `isInt64Value`, `isUInt64Value` and `tryParseInt64Value`
  never shipped in a release and are gone.
- `BigInteger` casts go through the same conversion helpers as the 64-bit
  ones: `(decimal)big` is `new Decimal(decimalTextFromBigInteger(big))` and
  `(BigInteger)dec` is `bigIntegerFromDecimal(dec)` (2.x: `big.toString()` /
  `BigInt(dec.toFixed(0))`, which rounded where C# truncates), an `int`
  converted to `BigInteger`, implicitly or by a cast, is `BigInt(i)` (2.x
  emitted the bare `number` for the implicit one), and `(int)dec` truncates
  before it reads the number (`dec.trunc().toNumber()`). The narrowing and
  floating-point casts of a `BigInteger` — `(int)`, `(uint)`, `(short)`,
  `(byte)`, `(double)`, `(float)` — and `(BigInteger)someDouble` were erased
  in 2.x; they call runtime helpers now (`int32FromBigInteger`,
  `doubleFromBigInteger`, `bigIntegerFromDouble`, …), which throw
  `OverflowException` where .NET does.
- `new T[n]` is supported now and emits an array filled with the element
  default: `0` / `0n` / `new Decimal("0")` for numbers, `false`,
  `"\u0000"` for `char`, `UUID.empty` for `Guid`, the zero member of an
  enum (`0 as E` when it declares none), and `null` for a string, a class,
  a nullable type or a type parameter constrained to `class`. 2.x reported
  `MS0001`, which other struct elements and unconstrained type parameters
  still do.
- Tuples and collection-expression spreads convert element by element where
  C# does: `(long, long) t = intPair;`, an `(int, int)` returned or passed
  as a `(long, long)`, `wide == narrow` / `wide.Equals(narrow)` between the
  two, and `List<long> l = [.. ints];` (also `HashSet<long>`, `long[]`,
  nested and nullable tuples) emit `[BigInt(p[0]), BigInt(p[1])]` /
  `...Array.from(ints, (e) => BigInt(e))`; a `foreach ((long, long) p in
  intPairs)` rebuilds each element the same way, and a cast tuple literal
  (`((long, long))(a, b)`) converts each element where it is written, in
  source order. In TypeScript, an explicit tuple conversion throws for a
  missing value, as .NET does, where a nullable tuple (`((long,
  long))nullablePair`, `foreach ((long, long) p in nullablePairs)`, nested
  ones included) or a nullable numeric element that crosses a lowered
  numeric conversion (`int?` to `long`) converts to a non-nullable one. A
  cast-literal element is unwrapped whatever nullable analysis says about
  it (only a value wrapped in place, `(int?)2`, converts without the
  check), and so is the cast of a whole nullable tuple, which follows the
  scalar cast (#629, below). A nullable element whose conversion lowers to
  nothing (`int?` to `int`, as
  in `((int, long))(int?, int)`, or `long?` to `long`, where the `null`
  lands in a `bigint` slot and fails later with a `TypeError`) and a
  nullable nested tuple with no converting element still keep `null`
  (#630). A converted string spread
  (`List<long> codes = [.. text];`) reports `MS0001` in TypeScript; the Dart
  target does not report it (#613).
- TypeScript: `x.Value` and `(T)x` on a `Nullable<T>` now always carry the
  missing-value throw, including after a `HasValue` / `!= null` check, after
  `!`, and in nullable-disabled code. Code that relied on an unguarded read
  of a missing value now throws `Error('Nullable object must have a
  value.')`, as .NET does. Use `GetValueOrDefault()` or `??` where a default
  is intended. Only a value wrapped where it is written (`((int?)5).Value`,
  `(int)(int?)x`) is read without the check. Dart output is unchanged: it
  still drops the check where nullable analysis calls the value present
  (#629).
- An operator group whose overloads return different types (`int operator
  +(M, int)` beside `long operator +(M, long)`) declares its dispatcher
  implementation as `any`, as method dispatchers do; 2.x declared the first
  overload's type, which did not type-check. Overloads that return one type
  keep it, and method and module dispatchers now tell that the same way: a
  group whose overloads all return one constructed type
  (`Task<OperationResult<Issue>>`) declares it on the implementation
  (`Promise<OperationResult<Issue>>`) where it declared `Promise<unknown>` /
  `any`.
- `FirstOrDefault`, `LastOrDefault`, `SingleOrDefault` and `List<T>.Find`
  return `default(T)` on a miss for a non-nullable value element (`0`, `0n`,
  `false`, `new Decimal("0")`, the enum's zero, `UUID.empty`), and the
  `defaultValue` overloads pass their argument: `longs.FirstOrDefault() + 1`
  is `1n` (#601). 2.x returned `null`. An element whose default no literal
  spells (a user struct, a tuple, `KeyValuePair` (so `dict.FirstOrDefault()`),
  `DateTime`, `DateTimeOffset`, `TimeSpan`, `DateOnly`, `TimeOnly`, an
  `[InlineWrapper]` struct, a `struct` type parameter, a `[StringEnum]`
  without a zero member) still gets `null`, now with an `MS0001` warning
  (#621); so does, without a warning, a type parameter
  that is not constrained to `struct` (unconstrained, `notnull`,
  `IComparable<T>`, `Enum` alone). `ElementAt` / `ElementAtOrDefault` /
  `DefaultIfEmpty` have no lowering yet (#617), `Min` / `Max` / `MinBy` over
  an empty or nullable `number` sequence still differ from .NET (#618), and
  the static call form `Enumerable.FirstOrDefault(xs)` is not lowered
  (#619). A default value typed wider than the source element
  (`dogs.FirstOrDefault(animal)`) runs correctly but does not type-check in
  the generated TypeScript.
- `metano-runtime`: `firstOrDefault`, `lastOrDefault` and `singleOrDefault`
  are overloads typed by their `defaultValue` (it was `T | null = null`):
  no default gives `T | null`, a `T` default gives `T`, and a nullable or
  optional default (`T | null`, `T | undefined`) gives `T | null`.
  Hand-written calls inside `linq(...)` keep compiling, with or without an
  explicit element type argument, with one exception: a default of a wider
  type than the elements (`linq(dogs, firstOrDefault(undefined, animal))`)
  needs the explicit type argument (`firstOrDefault<Animal>(undefined,
  animal)`). The default value no longer infers the element type, so a
  detached `firstOrDefault(undefined, 0)` is a term over `unknown` (write
  `firstOrDefault<number>(undefined, 0)`), and a default of an unrelated
  type is rejected. The declarations use `NoInfer`, so type-checking against
  `metano-runtime` needs TypeScript 5.4 or later; 5.3 with `skipLibCheck:
  true` reports nothing and silently reads `NoInfer` as `any`.
- Known gaps a 2.x project can meet after the upgrade: tuple and spread
  elements that convert to `decimal` are not converted, and the Dart target
  leaves the ones that convert to `double` or `BigInteger` (#606);
  conversion operators of one type still share a dispatcher that only
  reaches the first (#600).
- `[MapMethod]` / `[MapProperty]` lose the hidden `WhenInt64IsBigInt` named
  argument (it was honored only in Metano's own mappings).
- Interop declarations (`[Import]`, `[Emit]`, `[External]`, user
  `[MapMethod]` / `[MapProperty]` templates) exchange `bigint` with
  JavaScript; the compiler warns `MS0065` at each one.
- Overload dispatch decides `M(int)` vs `M(long)` by `typeof`; `object o =
  5UL; o is long` is now `true` (a raw `bigint` reads its range).
- `uint op int` promotes to `long` in C#, so those expressions produce
  `bigint` intermediates even in code that never names `long` (`u == i`
  emits `BigInt(u) === BigInt(i)`); so does an `int` passed to a BCL
  parameter that is a `long` (`new TimeSpan(i)`,
  `TimeSpan.FromMilliseconds(i)`, `DateTimeOffset.FromUnixTimeSeconds(i)`
  pass `BigInt(i)`). Floating-point → integer casts truncate now instead of
  being erased (`(int)3.7` is `3`).
- For authors of other targets: the core always produces
  `IrNumericConversion`, `IrIntegerOverflow`, folded 64-bit literals,
  `IrArrayCreation` with its element default, and the element conversion of
  an `IrSpreadExpression`; no extraction option turns them off. Both nodes
  also carry the integers of 32 bits or fewer (next section): an
  `IrNumericConversion` between two of them is a narrowing, and an
  `IrIntegerOverflow` may name any integer kind.
- The cost is documented and benchmarked (`bun run bench:int64`); code that
  does not need 64-bit range should keep `int` or `double`.

### ⚠ Integers of 32 bits or fewer narrow and check like C# (spec 012 FR-074–FR-077, #639)

`sbyte`, `byte`, `short`, `ushort`, `int` and `uint` stay JavaScript
`number`s. 2.x erased every conversion among them and never checked them;
3.0 lowers them in two layers:

- **Narrowing conversions (unchecked context)** keep the low bits with the
  native operators, with no runtime call: `(int)u` → `u | 0`, `(uint)i` →
  `i >>> 0`, `(short)i` → `(i << 16) >> 16`, `(ushort)i` → `i & 0xFFFF`,
  `(sbyte)i` → `(i << 24) >> 24`, `(byte)i` → `i & 0xFF`. `(uint)-1` is
  `4294967295` (2.x: `-1`) and `(byte)300` is `44` (2.x: `300`). A
  conversion that cannot change the value (a widening, the same type, an
  operand such as `x & 0xFF`) still emits nothing, and a constant is its
  folded literal.
- **Compound assignments and `++` / `--` on `sbyte`, `byte`, `short` and
  `ushort`** store the narrowed value, as the conversion C# inserts does:
  `b += 1` emits `b = (b + 1) & 0xFF`, on locals, fields, properties,
  indexers and array elements. `byte b = 255; b++;` is `0` (2.x: `256`).
- **`uint` bit patterns:** the result of `&`, `|`, `^`, `~` and `<<` on a
  `uint` is read back as unsigned (`(a | b) >>> 0`; 2.x returned a negative
  number when bit 31 was set), `>>` on a `uint` is the logical `>>>`, and
  `>>>` on an `int` yields an `int` (`(i >>> n) | 0`).
- **Checked contexts** (`checked(...)`, `checked { }`, the project's
  `CheckForOverflowUnderflow`) now throw `OverflowException` where C# does:
  a narrowing conversion calls `checkedInt32` / `checkedUInt32` /
  `checkedNarrowNumber`, and `+`, `-`, `*`, unary `-`, `++`, `--` and their
  compound forms on `int` / `uint` pass their result through `checkedInt32`
  / `checkedUInt32` (`i++` becomes `i = checkedInt32(i + 1)`). 2.x never
  threw. A project compiled with `CheckForOverflowUnderflow` therefore gets
  a `metano-runtime` call on every such operation. An `unchecked` block
  keeps the plain operators, but its results are not wrapped (the known gap
  below), so do not let a value that may have overflowed there reach a
  checked operation.
- **Checked conversions of nullable values** are checked now, for the
  64-bit integers too. Roslyn reports the checked flag for a plain numeric
  conversion only, so these were all emitted unchecked before:
  `checked((byte?)ni)`, `checked((int?)l)`, `checked((int)nl)`,
  `checked((int?)nullableDouble)`, `checked((ulong?)ni)`,
  `checked((long?)nullableULong)`, `checked((ulong?)nl)`.
- **Known gap:** `int` / `uint` arithmetic does not wrap in the default
  (unchecked) context. `int.MaxValue + 1` is `2147483648` where C# gives
  `int.MinValue`; values stay exact up to 2^53. Wrapping every integer
  expression (`(a + b) | 0`, `Math.imul(a, b)`) is deferred (#639, layer
  3). `int.MinValue / -1` returns `2147483648` instead of throwing. At the
  edges of the gap:
  - an unchecked overflow that feeds checked arithmetic throws: in a
    `CheckForOverflowUnderflow` project, `var h = unchecked(a * 31 + 7);
    return h + 1;` with `a = int.MaxValue` is `2147483625` on .NET and an
    `OverflowException` here, because `h` was never wrapped. Narrow the
    unchecked result through another type to wrap it
    (`unchecked((int)(uint)(a * 31 + 7))` emits `((a * 31 + 7) >>> 0) | 0`,
    exact while the value stays below 2^53);
  - a cast to the operand's own type emits nothing and does not wrap:
    `(int)(i + j)` and `(uint)(u1 - u2)` keep the unwrapped result, while
    `(uint)(i - j)` and `(int)(u1 + u2)` narrow;
  - `uint` bit patterns are normalized and `uint` arithmetic is not:
    `(a - b) | 0u` is C#'s value, `a - b` alone stays negative when it
    underflows;
  - `checked(a + a % b)` with `b == 0` throws `OverflowException` where
    .NET throws `DivideByZeroException` (the native `%` yields `NaN`).
- **Dictionary entries:** a compound assignment or an increment whose store
  needs one of these lowerings reports `MS0001` (`'counts[key]++' on a
  dictionary entry is not supported.`): `counts[key]++` or `counts[key] +=
  2` on a `Dictionary<string, int>` in a checked context, any such store on
  a `byte` / `sbyte` / `short` / `ushort` value, `flags[key] |= mask` on a
  `uint` value. The 64-bit forms already did. The compound shifts report it in
  the default context too: `d[k] <<= 1` and `d[k] >>>= 1` on an `int`
  value, `d[k] >>= 1` on a `uint` value. 2.x emitted `counts.get(key)++`
  for all of these, which is not valid JavaScript; a store on an `int`
  entry that needs no lowering (`counts[key]++`, `+=`, `>>=` in the default
  context) still does, and so does `>>>=` on a `uint` entry. Read, compute and write the
  entry in separate statements.
- Not covered: `char` conversions (#501), `decimal` sources (#521, #606),
  conversions to or from an enum, and `[Queryable]` expression trees keep
  their earlier lowering, with three visible exceptions: `checked(a - b)`
  on two values of an enum declared narrower than `int` is checked (C#
  types the difference as the underlying integer); `(byte)(int)c` on a
  `char` emits `c & 0xFF` on a string, which is `0` and does not type-check
  (TS2362, with or without `--strict`); and `checked(c + 1)`
  on a `char` now throws `OverflowException` where it returned a
  concatenated string. The last two wait for #501.
- `metano-runtime` adds `checkedInt32(value)`, `checkedUInt32(value)` and
  `checkedNarrowNumber(value, bits, signed)`.
- Dart: an `int` is 64-bit, so the same conversions and stores print
  `.toSigned(n)` / `.toUnsigned(n)` (`x.toUnsigned(8)`,
  `(b + 1).toUnsigned(8)`, `(i << n).toSigned(32)`,
  `(i.toUnsigned(32) >>> n).toSigned(32)`). A 32-bit shift count is not
  masked there, so any count outside 0..31, constant or not, differs from
  C# unless the whole shift is a constant expression (`a << 32` is `0`, C#
  gives `a`), and a negative count throws `ArgumentError`. Dart never throws in a checked
  context: checked `int` / `uint` arithmetic prints as its unchecked form
  (`checked(a + b)` → `a + b`, no wrap), and a checked conversion or narrow
  store prints the narrowing of its unchecked form.

### ⚠ Overload factories, fast paths and direct call sites (spec 013)

The full guide, naming rule included, is [docs/overloads.md](docs/overloads.md).

- Generated code calls the overload C# bound: `new Money(19.9m)` →
  `Money.fromAmount(…)`, `: base(amount)` → `super(Money.byMoneyAmount, …)`,
  `d.Add(1)` → `d.addX(1)`, `base.Add(1)` → `super.addX(1)`, operators →
  `Money.__addMoneyInt32(a, b)`, overloaded module functions and extensions →
  their exported fast paths, with omitted defaults passed explicitly. The
  dispatchers stay public for hand-written TypeScript, which is bypassed when
  it patches a generated constructor's or dispatcher's runtime branches:
  override the fast path instead, and implement the fast paths of a generated
  interface (TS2420).
- Static binding: `object o = "s"; F(o);` with `F(object)` / `F(string)` now
  calls `F(object)` in generated code, as C# does (the 2.x dispatcher chose by
  runtime type).
- New public members: per constructor overload a `protected static readonly`
  selector (`byMoneyAmount`) and a factory (`fromAmount`, with the overload's
  accessibility; `static override` when it keeps an inherited factory's name);
  per method overload an addressable fast path with its overload's
  accessibility (`override` / `abstract` where C# has them, declared on
  interfaces); exported module fast paths in the barrels. A derived class
  inherits the base factories it does not redeclare.
- Renamed fast paths (exact CLR spellings, root-anchored names): `fInt` →
  `fInt32`, `gLong` → `gInt64`, `wLong` / `wULong` → `wInt64` / `wUInt64`,
  `pickLong` / `pickULong` → `pickInt64` / `pickUInt64`, `sumIntArray` →
  `sumInt32Array`, `hIntOrNull` → `hInt32OrNull`, `identityValue` →
  `identityT`, `now` → `nowDefault`, `areaSide` → `areaS`; operator helpers
  `__addAcctLong` / `__addAcctULong` → `__addAcctInt64` / `__addAcctUInt64`
  (every `Int`, `Long`, `ULong`, `Bool`, `Float` spelling); duplicate 2.x
  names split (`uInt32` / `uUInt32`, `lListOfInt32` / `lInt32Array`,
  `kNumericsDecimal` / `kOtherDecimal`); a `From`-style fast path a factory
  claims takes `$` (`fromAmount$`).
- `[Name]` on one overload pins its suffix only: an operator overload's
  `[Name("scaled")]` (`__scaled`) becomes `__multiply` plus the fast path
  `__multiplyScaled`; a module or extension overload's `[Name("text")]`
  (`textS`) becomes `twiceText`; an interface overload's `[Name("side")]`
  (`side(s)` beside `area(w, h)`) becomes `area(s)` plus the fast path
  `areaSide`; a class method overload's `[Name("addText")]`, ignored in 2.x
  (`addS`), becomes `addAddText`. Conversion operators keep their `[Name]`
  (`__toInt`).
- Branded companions (`[Branded]` / `[InlineWrapper]`): every overloaded
  static group now exports one function per overload beside its dispatcher
  (`Tag.sL`, `Tag.sU` beside `Tag.s`; in 2.x they were namespace-local), and
  generated code calls the one C# bound: `Tag.S(new UId(1))` →
  `Tag.sU(UId.create(1n))`. This is new public surface on the namespace, and
  it fixes calls the dispatcher resolved to another overload (a branded value
  beside its primitive, `long` / `ulong`, `int` / `double`, `object` /
  `string`). The dispatcher is unchanged. A function of a non-public overload
  is tagged `/** @internal */`, and a name already taken in the namespace
  takes `$` with `MS0067`. An overloaded operator or conversion group keeps
  its per-overload functions local to the namespace: generated code does not
  apply the operators of a branded type through them yet (#599).
- `[JsonFactory]` on a method of an overloaded group is now `MS0034` (error):
  `[JsonFactory] From(string)` beside `[Name("num")] From(int)` used to
  generate a descriptor calling the dispatcher.
- New diagnostics: `MS0067` (warning: a generated name was taken and took
  `$`), `MS0068` (error: a user member takes a generated fast path or factory
  name), `MS0069` (warning: a generic interface with overload groups
  implemented more than once keeps runtime dispatch); `MS0003` also reports the
  naming dead end and invalid or ignored `[Name]` pins.
- `stripInternal` is unsupported for a package consumed by other Metano
  packages, whose generated code calls its `internal` factories and fast paths.
- Upgrade packages and consumers together: a 3.0 consumer with a project
  reference calls factories and fast paths a 2.x-built producer lacks; a
  metadata-only reference keeps the dispatcher calls. Regenerate library
  packages first: a consumer transpiled on 3.0 against the generated
  TypeScript of an older library fails to type-check (TS2339 on the missing
  member) and throws a `TypeError` at run time, on bound companion calls
  (`Tag.sU`) as on every other fast path.
- Dart (experimental): overloaded constructors become named constructors
  (`Dimension.fromSize`) and overloaded methods fast paths (`addX`), with
  direct call sites, instead of the primary overload alone; `[Name]` on an
  overload pins its suffix there too, and call sites spell a method's `[Name]`.

### ⚠ Catch clauses lower to one `catch` with a chain (spec 011 FR-015, partial; #628)

- A `try` with several catch clauses emits one `catch (e$)` that tests the
  caught value against each clause in source order; 2.x emitted one `catch`
  block per clause, which is a JavaScript syntax error.
- A typed clause now filters: a lone `catch (UserException)` runs only for
  that class (and the classes derived from it) and rethrows every other
  value. 2.x caught everything there.
- A `when` filter is honoured: the clause runs only when it holds, and the
  next clause is tried otherwise. 2.x ignored the filter.
- `throw;` rethrows the caught value (2.x emitted `throw null;`), also after
  the clause's variable was reassigned; Dart prints it as `rethrow;`.
- A clause on an exception type that is not transpiled (a BCL exception such
  as `catch (InvalidOperationException)`, or one of another library) tests
  `instanceof` the exception's `metano-runtime` class (see the next
  section, #651). It therefore does not catch a thrown value that is not an
  instance of that class (a string, a plain object, a plain `Error`, a
  cross-realm `Error` from an iframe, `node:vm` or a Jest sandbox), which
  `catch (Exception)` and a general `catch` still do.
- New `MS0001` warnings: a clause on a type parameter; an exception filter
  that declares a variable or passes an `out` argument. On Dart, which keeps
  its `on T catch` clauses, every exception filter is reported. A clause on
  a BCL exception type without a runtime class is the `MS0045` error of the
  next section.
- A filter runs after the `finally` blocks between the throw and the clause
  (.NET runs it before them). An exception thrown by a filter is treated as
  false (`tryFilter`, #651).

### ⚠ BCL exceptions are `metano-runtime` classes (spec 011 FR-013, FR-014, FR-016; #651)

- `new InvalidOperationException("x")` emits `new InvalidOperationException("x")`
  imported from its own module
  (`metano-runtime/system/exceptions/invalid-operation-exception`); 2.x emitted
  `new Error("x")`. The arguments pass by role in the runtime constructor's order, and the
  runtime class composes `message` as .NET does (`new ArgumentException("bad", "p")`, not
  `new Error("bad (Parameter 'p')")`; `new ArgumentOutOfRangeException("p", undefined, "m")`
  for .NET's `(paramName, message)` overload). The inner exception is the second constructor
  argument instead of the `{ cause }` option, and is still exposed as `cause`; a parameter
  named `inner` (`NotImplementedException`, `MissingMethodException`) now counts, where 2.x
  dropped it.
- The mapped set is the runtime's exception hierarchy: `Exception`, `SystemException`,
  `InvalidOperationException`, `ArgumentException`, `ArgumentNullException`,
  `ArgumentOutOfRangeException`, `KeyNotFoundException`, `IndexOutOfRangeException`,
  `FormatException`, `ArithmeticException`, `OverflowException`, `DivideByZeroException`,
  `NotSupportedException`, `NotImplementedException`, `InvalidCastException`,
  `NullReferenceException`, `MissingMethodException`, `ObjectDisposedException`,
  `OperationCanceledException`, `TaskCanceledException`, `TimeoutException`,
  `System.Text.Json.JsonException` and `SwitchExpressionException`, declared with
  `[ExportFromBcl]` in `Metano/Runtime/Exceptions.cs` (a project can map another exception to
  its own class the same way; such a class takes `(message, innerException)`).
- A user exception deriving from a BCL exception extends its runtime class
  (`class InvalidSlugException extends ArgumentException`), and a BCL exception in type
  position names it (`error: Exception`, 2.x `error: Error`). Hand-written TypeScript that
  passes a plain `Error` where a C# `Exception` parameter is typed no longer type-checks
  (`new Exception(error.message, error)` wraps one); at run time an overload dispatcher still
  accepts it.
- `error.name` is the C# type name (`"InvalidOperationException"`, and a user exception's own
  name, `"UnsupportedCurrencyException"`; 2.x `"Error"` for every exception), and
  `String(error)` / `error.toString()` is .NET's format with the full type name
  (`Shop.UnsupportedCurrencyException: …`, 2.x `Error: …`). Generated exception classes declare
  `override readonly name` (unless they declare a `Name` member of their own) and override the
  runtime's `$typeName` / `$typeNamespace` getters for this.
- `instanceof Error` stays `true` for every exception. `is` / `as` / type patterns, switch arms,
  overload dispatchers and `catch` clauses test `instanceof` the runtime class, so they tell
  BCL exceptions apart: `ex is ArgumentException` is `false` for an
  `InvalidOperationException`, `catch (OverflowException)` no longer takes the
  `FormatException` that `long.Parse("zz")` throws, and a BCL-typed clause ahead of another
  clause no longer reports `MS0001`. Tests on `System.Exception` itself stay
  `instanceof Error`, so a JavaScript error is an `Exception`; `catch (Exception)` and a general
  `catch` still take every thrown value. Known limitation: an overload dispatcher tries its arms in declaration
  order, so with `F(Exception)` declared before `F(ArgumentException)` a call from hand-written
  JavaScript takes the first arm for an `ArgumentException` (C# calls bind statically; user
  classes behave the same in 2.x).
- **A typed clause takes a JavaScript error as .NET would** (resolved by `toException`, spec 011
  FR-015, #651). In 2.x every BCL-typed clause tested `instanceof Error`, so
  `catch (NullReferenceException)` around a `null` dereference took the `TypeError` by accident;
  the first #651 slice made it reach `catch (Exception)` or a general `catch`; now the chain
  normalizes the caught value once (`const e0 = toException(e$);`) and the arms test and bind
  `e0`: a `TypeError` is a `NullReferenceException`, an `AbortError` a `TaskCanceledException`,
  any other `Error` (a `RangeError`, a `SyntaxError`) an `Exception` that keeps its `message` and
  `stack` and holds the original as `innerException` / `cause`, and a thrown non-`Error` value an
  `Exception` carrying its text. A `catch (Exception e)` that reads `e` gets the normalized
  value; `throw;` still rethrows the original. A `when` filter runs through `tryFilter`, so a
  filter that throws counts as `false`. A `TypeError` thrown on purpose by third-party JavaScript
  is also a `NullReferenceException`. Still open: Dart's `is` chain and the `TsTryStatement` node.
- A BCL exception outside the mapped set (`IOException`, …) reports `MS0001` where it is
  constructed and is emitted as `namedException("System.IO", "IOException", message, inner)`:
  a runtime `Exception` whose `Message` is .NET's (2.x too) and whose `name` / `toString()`
  report the C# type. A user exception deriving from one extends `Exception` and reports
  `MS0001` at its base list (its .NET ancestors' clauses do not take it). An `is` / `as` /
  pattern / `catch` clause on one is the new `MS0045` error (`UnanswerableRuntimeTypeTest`):
  testing `Exception` instead would take every exception.
- The argument guards lower to runtime functions with .NET's messages and the
  `[CallerArgumentExpression]` parameter name: `ArgumentNullException.ThrowIfNull`,
  `ArgumentException.ThrowIfNullOrEmpty` / `ThrowIfNullOrWhiteSpace` and the
  `ArgumentOutOfRangeException.ThrowIf*` comparisons. A comparison guard maps only for the
  values the runtime compares as .NET does: the sign guards for numbers and `char` (the sign
  bit: `-0`, a `decimal` `-0.0m` and `NaN` are negative); the ordered ones also for `bool` and
  the date and time types; `ThrowIfEqual` / `ThrowIfNotEqual` for those, strings, `Guid`,
  enums, transpiled structs, record structs and sealed records (generic ones included, each type argument read as the type it names) whose fields are such values all the way down, read from source (`[PlainObject]` ones included) and tuples of them,
  compared by value. Over another `T` (an ordered `string` or `Guid`, a class, an array,
  `object`, `DateTimeOffset` for equality, a type parameter, a record or struct holding one,
  a generic record with a class argument) it reports `MS0001`. Known gap: `Guid.Parse` keeps the text's letter case,
  so two `Guid`s parsed from differently cased text compare unequal. The message
  texts are .NET's, but values quoted inside a message are formatted by JavaScript, not .NET (`true` for `True`, an ISO date for `1/2/2024`, `PT5M` for a `TimeSpan`'s `00:05:00`, `1e+21`, `[object Object]` for a record). Any other static member of an exception
  type (`ObjectDisposedException.ThrowIf`) reports `MS0001`, as in 2.x.
- The runtime throws its own classes everywhere it reproduces a .NET failure: 32-bit integer
  division by zero (`DivideByZeroException`), `decimal.Parse(s)` and `decimal.Parse(s, provider)`
  (`FormatException` / `OverflowException`, 2.x decimal.js's `DecimalError`, and no overflow
  check; the `NumberStyles` and span overloads keep 2.x's `new Decimal(s)`), the `DateOnly`
  / `TimeOnly` / `DateTime` component constructors (`ArgumentOutOfRangeException`, 2.x
  Temporal's `RangeError`, which also accepted year 0), a negative array length
  (`OverflowException`, 2.x `RangeError`), a non-exhaustive switch expression
  (`SwitchExpressionException`, an `InvalidOperationException`, with .NET's message and the
  unmatched value; 2.x `Error("Non-exhaustive switch expression")`), `string.Replace` with a
  null or empty old value, `Dictionary.Add` with a null or duplicate key
  (`ArgumentNullException` / `ArgumentException`), the LINQ terminals
  (`InvalidOperationException`, now with .NET's messages: `First()` on an empty sequence says
  `Sequence contains no elements`, not `… no matching element`) and `Math.Round` /
  `decimal.Round` with an invalid digit count or mode (`ArgumentOutOfRangeException` /
  `ArgumentException` with .NET's messages, 2.x `RangeError`). `JsonException` extends
  `Exception` (2.x `Error`) and lives in `metano-runtime/system/exceptions/json-exception`
  (still exported from `metano-runtime/system/json`).
- Still pending (they throw nothing or a JavaScript error, as in 2.x, so a typed clause does not
  take them): indexers out of range (`List<T>`, arrays, `string`), a `Dictionary` indexer on a
  missing key, `Substring` / `PadLeft` / `new string(c, n)` with bad arguments,
  `Enumerable.Range` / `Repeat` / `ElementAt` / `Max` on bad input, `Guid.Parse`, decimal
  division by zero and narrowing conversions of a `decimal`; the unmapped parsers
  (`int.Parse`, `double.Parse`, `Enum.Parse`, `DateTime.Parse`, `DateOnly.Parse`,
  `TimeSpan.Parse`, `Convert.ToInt32(string)`) report `MS0001`.
- Dart output is unchanged except where the call itself changed for every target: a call to a
  method or constructor with a `[CallerArgumentExpression]` parameter now passes the caller's
  text (`ArgumentNullException.throwIfNull(x, 'x')`), and an exception constructor whose inner
  parameter is named `inner` no longer binds its arguments to temporaries. A `$` in a Dart
  string or `char` literal is now escaped (2.x emitted it bare, which Dart reads as an
  interpolation).
- The runtime's value equality (`valueEquals` / `valueHashCode`) now tells `TimeSpan` values
  apart: before, any two durations compared equal and hashed alike. This changes a record's or
  `[PlainObject]` record's `equals` and `==`, and `HashSet<Record>` and `Distinct` over records
  (which compare by value), when the records hold a `TimeSpan`: equal lengths are equal (`PT5M`
  and `PT300S`), and a duration with weeks, months or years, read from ISO text, compares field
  by field. Unchanged, by reference: `Dictionary<Record, _>` keys, and `HashSet` / `Dictionary` /
  `Distinct` over bare `TimeSpan`s (the runtime collections of spec 011 change that).
- A `[MapMethod]` template's generic type argument is imported only when the template embeds
  it as `$T<n>`, and its receiver only when the template embeds `$this` or names the
  receiver's type; before, a guard's `[PlainObject]` type argument was imported as a value
  and a static mapping called through a `using` alias imported the alias. A `using` alias of a
  type from another package imports the export under the alias
  (`import { Status as State }`).
- A call to a method or constructor with a `[CallerArgumentExpression]` parameter (baseline
  FR-052) passes the caller's argument text, as C# does; an omitted default before that
  parameter is passed as `undefined` in TypeScript when the callee is a transpiled,
  non-virtual method or constructor that applies the same default itself, and as the default
  the call site sees otherwise (an `[Import]` / `[External]` callee, a delegate, an interface
  or virtual member, whose implementation may declare another default). The text is also
  filled for extension syntax on a transpiled extension method, `base(...)` / `this(...)`
  initializers, an explicit `.Invoke(...)` and `[Emit]` callees (#676). 2.x
  passed `null`, and wrote a skipped enum default with a lower-cased member name
  (`Level.high`).

### ⚠ Unimplemented LINQ overloads report `MS0001` (baseline FR-017, partial; #648)

- A LINQ call the runtime operators do not implement used to transpile
  silently and run with a wrong result or throw; it now reports `MS0001` (a
  warning, so the build still succeeds unless warnings are treated as errors)
  at the method name and emits an expression that throws
  `Unsupported expression: …` at run time. The supported overloads are listed
  in [docs/bcl-mappings.md](docs/bcl-mappings.md#supported-overloads); a
  supported call emits the same TypeScript as before.
- Affected: another overload of a mapped operator
  (`Aggregate(seed, func, resultSelector)` dropped the result selector,
  `GroupBy(key, element)` ignored the element selector, `Aggregate(func)` and
  the tuple `Zip(second)` threw); a comparer argument, which every operator
  ignored (`OrderBy(k, comparer)` sorted ascending); a queryable
  `ToDictionary(k)`, whose tree landed in the value-selector slot and threw;
  and a `System.Linq` method nothing lowers, in the extension or the static
  form, which became a member call (`xs.Join(…)` returned the string of
  `Array.prototype.join`; `ToLookup`, `GroupJoin`, `SequenceEqual`, `Cast`,
  `ElementAt`, `AsQueryable` outside a chain threw).
- A comparer that is `null` only at run time (a parameter or variable) used
  to give the default comparison by accident and now reports and throws; a
  `null` or `default` literal comparer lowers as the comparer-less overload,
  as before, now without a type error.
- A queryable `Aggregate(seed, func)` no longer passes its expression tree to
  `aggregate`, which reads none (it ran, with a `TS2554` type error).
- Dart output and diagnostics are unchanged.

### ⚠ Array calls that C# 14 binds to `MemoryExtensions` (baseline FR-016; #657)

- C# 14 converts an array (and a string) to a span implicitly, so
  `array.Contains(x)`, `array.SequenceEqual(other)` and the other span
  extensions bind to `System.MemoryExtensions` instead of `System.Linq`. They
  were emitted by name, with no diagnostic. Most became member calls a
  JavaScript array does not have (`array.contains(x)`,
  `array.sequenceEqual(other)`), which failed `tsc` and threw at run time.
  Some ran with a wrong result: `array.Sort()` sorted numbers as strings
  (`[10, 9, 100]` gave `10,100,9`), `array.LastIndexOf(x, null)` and
  `text.EndsWith(x, null)` read the `null` comparer as a position, and
  `array.IndexOf(otherArray)` looked for the array as an element.
- Fixed: `array.Contains(x)` emits `array.includes(x)`, the output of
  `List<T>.Contains`. A comparer that is omitted or the `null` constant
  (`null`, `default`, a cast or a `const`) is dropped from every
  `MemoryExtensions` call (`array.IndexOf(4, null)` emits `array.indexOf(4)`,
  `text.EndsWith('b', null)` emits `text.endsWith("b")`), also when a named
  argument is written (`nullables.Contains(value: x)` emits
  `nullables.includes(x)`).
- Unchanged, now through declarative mappings: `array.IndexOf(x)` /
  `LastIndexOf(x)` (`indexOf` / `lastIndexOf`), the searches of a
  `ReadOnlySpan<char>` over a string (`StartsWith`, `EndsWith`, `IndexOf`,
  `LastIndexOf` with a char or a string, the parameterless `Trim` /
  `TrimStart` / `TrimEnd`, which become the string methods; also on a
  `string` receiver written as a cast, `((string)o).StartsWith(span)`),
  `Span<T>.Reverse()` (`reverse()`, in place) and `array.Sort(comparison)` /
  `span.Sort(comparison)` (`sort(comparison)`, as `List<T>.Sort`).
  `array.Reverse()` binds `Enumerable.Reverse` and is unchanged.
- Behaviour change: every other `MemoryExtensions` call reports `MS0001` (a
  warning) at the method name and emits an expression that throws
  `Unsupported expression: UnloweredSpanCall` at run time: a comparer that is
  not the `null` constant, a `StringComparison` overload, `SequenceEqual`,
  the parameterless `Sort()`, `Sort(comparer)`, `BinarySearch`,
  `IndexOfAny`, `ContainsAny`, `Count(value)`, `AsSpan`, `Trim(c)`, the static
  form, a string receiver such as `text.Count('a')`, and the string searches
  (`StartsWith`, `EndsWith`, the `Trim` family, the subsequence `IndexOf` /
  `LastIndexOf`) on an array (`char[]` included) or a `Span<char>`, which
  lower to JavaScript arrays (`array.IndexOf(otherArray)`,
  `chars.IndexOf("bc")`).
- `Sort()` reports for every element type. Its previous output,
  `array.sort()`, compared the elements as strings: it happened to sort
  right, on the inputs tried, for `char[]` and `bool[]` arrays, the temporal
  types (`DateOnly`, `DateTime`, `TimeOnly`) and small numeric enums, and
  was wrong for numbers from 10 up, `long`, `decimal`, `string` (culture
  order), string enums, `bool?` and `Guid`. All of them report until the
  runtime sort helper that picks the default comparison by element type
  lands (#663). Workaround: pass the
  comparison, `a.Sort((x, y) => x - y)` for numbers,
  `a.Sort((x, y) => x < y ? -1 : x > y ? 1 : 0)` for `char`,
  `a.Sort((x, y) => x == y ? 0 : x ? 1 : -1)` for `bool`.
- A lookup over a tuple element (`pairs.Contains((3, 4))`) lowers to
  `includes` and reports `MS0001`, as the `List<(int, int)>` lookup does: the
  tuples lower to arrays, compared by reference.
- Known limitations, shared with `List<T>`: `includes` and `indexOf` compare
  records, record structs, `decimal` and `DateTime` values by reference,
  `indexOf` / `lastIndexOf` do not find `NaN`, and `sort(comparison)` is
  stable where .NET's sort is not.
- Known limitations, emitted with no diagnostic as before: a
  `ReadOnlySpan<char>` over a `char[]` lowers to an array, so its
  `StartsWith` / `EndsWith` / `Trim` throw and `IndexOf("ab")` /
  `LastIndexOf("ab")` return `-1`; a string searched for a `char[]`
  (`text.IndexOf(chars)`, `text.StartsWith(chars)`) compares with the
  array's string form and answers wrongly; a `Memory<T>.Span` receiver
  throws (`Memory<T>` is not mapped).
- Dart output and diagnostics are unchanged.

### ⚠ Interpolation format and alignment clauses are honored or reported (baseline FR-051; #323)

- A format or alignment clause of an interpolation hole used to be dropped
  silently (`$"{n:D2}"` printed `3`, `$"{price:F2}"` the raw number, `{x,8}`
  no padding). TypeScript now calls one `metano-runtime` formatter per hole,
  picked by the value's type: `formatInteger(n, 32, "D2")`,
  `formatDouble(price, "F2")`, `formatInt64(l, "E2")`, and
  `alignValue(x, 8)` for an alignment alone. `ToString(format)` on `int`,
  the narrower integers and `double` calls the same formatter (it emitted
  `n.toString("D2")`, a `RangeError` at run time). The standard formats
  `G R F N E P C` (+ `D X` on integers) print what .NET prints in the
  invariant culture, any precision; a `double` rounds its exact value half to
  even (`2.675` with `F2` is `2.67`, `0.125` is `0.12`), as .NET Core 3.0+
  does. See [docs/bcl-mappings.md](docs/bcl-mappings.md#number-formatting-format-strings-and-interpolation-clauses).
- A clause the runtime does not format now reports `MS0001` (a warning) at the
  hole or the format argument and emits an expression that throws
  `Unsupported expression: UnsupportedFormat` where it is evaluated (in a
  static field initializer, when the module is imported): a custom numeric
  format (`0.00`, `#,##0`), the integers' `B`, and any other format on
  `decimal`, `float`, `Half`, a date or time, an enum, an `IFormattable` type,
  `object` or a type parameter. A `ToString(format)` whose format is not a
  constant calls the formatter on an integer or a `double`, which decides at
  run time: a `null` format is `G`, a custom format or `B` throws
  `NotSupportedException` naming the format, an invalid one `FormatException`.
- Formats that already printed .NET's text keep printing it: a format on a
  type that is not `IFormattable` (a `string`, `bool`, `char`, user class,
  record or struct) is ignored, as in C#; a `Guid`'s `D`, a numeric enum's `D`,
  a `[StringEnum]`'s `G` / `F`, a `DateOnly`'s `O` and `yyyy-MM-dd` and a
  `BigInteger`'s `G` / `R` / `D` print the clause-free text; a hole on a type whose `ToString(string)` has
  a declarative mapping lowers through it (`{g:N}` is `g.ToString("N")`).
- `ToString(format)` of any other BCL type used to be emitted as written,
  printing the wrong text (`12.5m.ToString("F2")` printed `12.5`) or throwing
  `RangeError` / `TypeError` (`BigInteger`, an enum, `nint`, `DateTime`,
  `v.ToString("D2", null)` with `T : IFormattable`) without a diagnostic. It now
  follows the hole's rule: a mapping or a default-text format lowers it, the
  rest reports `MS0001` at the format argument. `nint` / `nuint` call
  `formatInt64`; `Guid` gains `B` / `P` (and `b`, `p`, `n`). A user type's own
  `ToString(string)` is unchanged. `Guid`'s `X` still prints the hyphenated
  text through the fallback mapping (#657). Custom patterns stay reported, even
  where they equal the default text (`{b:#,##0}` on a `sbyte` / `byte`,
  `{d:yyyy'-'MM'-'dd}` on a `DateOnly`, `BigInteger`'s `D0` / `D1`).
  `value?.ToString(format)` and an empty or `null` format behave as the plain
  call with the type's default format. A static `ToString`
  (`Convert.ToString(s)`) is not a format call. The format-ignored rule reads
  the static type: a non-sealed class whose run-time value is `IFormattable`
  prints its default text.
- `long` / `ulong` gain `E`, `P` and `C` (they reported `MS0066` and threw),
  `R5` formats as `G5`, as in .NET, and a `long?` hole with a clause now
  formats instead of dropping the clause.
- A hole with a clause passes a nullable value to the formatter, which prints
  `null` as `""`, as the null-safe hole did. A hole without a clause, and
  `ToString()` without a format, emit exactly what they emitted before (the
  default conversion of `bool`, enums, `decimal` and `double` stays #308 /
  #662, and an alignment pads that text).
- Dart honors no clause yet: a hole with a clause (other than an ignored
  format), and every BCL `ToString(format)`, report `MS0001` and throw
  `UnsupportedError` instead of dropping the clause (or emitting
  `n.toString('D2')`).

### Generated code type-checks under `noUncheckedIndexedAccess` (baseline FR-069; #670)

- An array, `List<T>` or `string` element read is emitted as `values[i]!`, since C# types it `T`
  where the flag types the JavaScript read `T | undefined`; a nullable element is
  `(values[i] ?? null)`, because a `!` would strip its own `null`. A write target
  (`values[i] = v`, `??=`) stays bare and a compound assignment or `++` asserts it
  (`values[i]! += v`). In a `?.` chain the final `a?.[i]` is left unchecked (the chain already
  yields `null`). The output differs only by the `!` / `?? null`; run-time values are unchanged
  and an out-of-range read still gives `undefined` (C# throws; #651's FR-016 list keeps that
  gap). A `Dictionary` read (`d.get(k)`) is not covered.

### JSON: `JsonIgnoreCondition.WhenWritingNull` is mirrored (baseline FR-068; #667)

- A context with `DefaultIgnoreCondition = WhenWritingNull`, and a member with
  `[JsonIgnore(Condition = WhenWritingNull)]` (or `WhenWritingDefault` on a nullable member,
  whose default is `null`), leave a `null` member out of the written JSON, as System.Text.Json
  does; `[JsonIgnore(Condition = Never)]` keeps writing it under such a context. The property
  spec gains `omitWhenNull: true`; reading is unchanged. `MS0037` no longer reports these;
  `WhenWritingDefault` on a non-nullable member (a `0` or `false` default) and a context-wide
  `DefaultIgnoreCondition = WhenWritingDefault` still do.

### Dart `[StringEnum]` enums are valid Dart (baseline FR-070; #677)

- A `[StringEnum]` member keeps its C# name as the Dart identifier (a `[Name("in-progress")]`
  value used to become the identifier) and the enum declares `final String value;` and
  `const E(this.value);`.

### Class fields print without blank lines between them (baseline FR-084; #682)

- Formatting only, no behaviour change: in generated TypeScript, consecutive single-line
  class fields print one after another, with no blank line between them. A field that prints
  on more than one line (a block-form initializer, or a field with a doc comment) keeps a
  blank line above and below. One blank line still separates the fields from the
  constructor, accessors and methods. Every golden and generated sample changes by blank
  lines only. Dart output is unchanged.

### ⚠ `Metano.Build` becomes `Metano.Build.TypeScript` (baseline FR-085 to FR-087; #328)

- The MSBuild package is now one package per language target (ADR-0029).
  `Metano.Build.TypeScript` replaces `Metano.Build`, which gets no 3.x version
  and will be deprecated on nuget.org. Swap the `PackageReference`; every
  `Metano*` property keeps its name. A project that imports the targets by
  path imports `Metano.Build.TypeScript.targets` (next to
  `Metano.Build.Common.targets`).
- Each setting `Metano<S>` is the global value and `MetanoTs<S>` overrides it
  for the TypeScript target. With more than one target, prefer the prefixed
  form of `MetanoCompilerProject`, `MetanoExtraArgs` and
  `MetanoPostBuildCommand`: the global value reaches every enabled target.
  Two targets resolving to the same output directory fail with the new
  `METANOBUILD002` error.
- Settings are resolved when the build runs, so values set in
  `Directory.Build.targets` now apply (2.x ignored a `MetanoOutputDir` set
  there).
- `MetanoPostBuildCommand` no longer runs for a disabled target
  (`MetanoEnabled=false`); it still runs on every build of an enabled one,
  also when the transpile is up to date. `BeforeTargets` / `AfterTargets`
  hooks on `MetanoTranspile` keep their 2.x order: a `BeforeTargets` hook can
  still set `Metano*` properties or add `MetanoAsset` items.
- The toolchain key file is renamed
  `<project>.MetanoToolchain.typescript.cache`, so the first 3.0 build reruns
  the transpile once. A `Metano.Build.TypeScript` packaging smoke test now
  gates CI and the release.

### Toolchain

- The Roslyn packages (`Microsoft.CodeAnalysis.*`) move from 5.3.0 to 5.9.0.

### Import resolution, packaging and sample builds (#655, #675, #504, #356, #368, #678)

- A name the emitted code binds itself (a `catch` parameter, a chain's caught value, a
  `foreach` variable, a parameter, a local) no longer resolves to a module function another
  file exports under that name, so it no longer adds an import that can close an import cycle
  (`ReferenceError: Cannot access 'X' before initialization` under Node, `MS0005`).
- Every `using` alias a file spells now binds an import (`import { Widget as W1, Widget as W2 }`),
  also beside an `[ImportAlias]` pin of the same type; a `[NoContainer]` factory named like an
  aliased type is imported beside it; an aliased cross-package enum's synthesized default
  imports the enum; a type renamed with `[Name]` is called by its emitted name.
- **Templates name their receiver's type with `$Type`.** The text scan that imported a type a
  static `[MapMethod]` / `[MapProperty]` template named is gone: a user template such as
  `new Decimal(parseDecimalText($0))` must now be written `new $Type(parseDecimalText($0))`,
  and a user `[Emit]` that names its own class uses `$Type` too (`[Emit("$Type.make($0)")]`).
- A call that writes its type arguments to a transpiled generic method keeps them
  (`Guard.throwIfEqual<Shape>(circle, square)`); TypeScript no longer infers the type from the
  first operand only. A call that passes a `null` literal where a written type argument is not
  nullable in TypeScript (`Gen<string>(null)` in nullable-oblivious code) leaves the type to
  inference, as 2.x did.
- Two project types printed under one name that one file refers to (`Na.R23` and `Nb.R23`) now
  report `MS0070` at the second reference instead of silently binding one module.
- `package.json#sideEffects` lists the `[ModuleEntryPoint]` and `[StrictUnionGuard]` variant
  modules (their `dist` `.js` and source `.ts` paths) instead of a flat `false`, so bundlers
  keep a side-effect-only import of them; regeneration upgrades the earlier `false`. The
  compiled path follows the package's own `#/*` import target when the consumer retargeted it
  (`./lib/*` in a Vite app), and a hand-written entry that is not a string is kept as written.
- The `hello-world`, `sample-counter-v5` and `sample-queryable-sqlite` TypeScript builds are
  fixed, and CI builds every sample.
- **⚠ Target API:** `ITranspilerTarget.AdoptCachedOutput` takes the restored state as one
  `CachedTargetOutput` record (`Files`, `PackageDependencies`, `ModuleSideEffectFiles`):
  `AdoptCachedOutput(IrCompilation ir, Compilation? compilation, CachedTargetOutput cached)`.
  A custom target that overrides it reads `cached.Files` and `cached.PackageDependencies`
  instead of the 2.x `files` and `packageDependencies` parameters.

### ⚠ BCL members that diverged from JavaScript call runtime helpers (baseline FR-014, FR-053–FR-055; #661, #673, #668, #308, #465)

These members produced a wrong value, or none, in 2.x; each now calls a `metano-runtime`
function with .NET's semantics and exceptions, checked against real .NET (bun and Node) by
the rows of `tests/BclReference`.

- **`string` members (#661).** `s.Substring(i, n)` was `s.substring(i, n)`, which reads `n` as
  an end index (`"abcdef".Substring(1, 2)` printed `"b"`); it is `stringSubstring(s, i, n)` now,
  and so are `Remove`, `Insert`, `PadLeft` / `PadRight`, `ToCharArray(i, n)`, `IndexOf` /
  `LastIndexOf` with a start, count or `StringComparison`, `StartsWith` / `EndsWith` /
  `Contains` with a comparison, `Trim` / `TrimStart` / `TrimEnd` with characters, every `Split`
  with characters, a count or options, and `string.Join(sep, values, start, count)`. They throw
  `ArgumentOutOfRangeException` / `ArgumentNullException` for a bad argument where
  JavaScript clamps, swaps or ignores it. `StringComparison` and `StringSplitOptions` are
  `metano-runtime` enums now (they were unresolved identifiers). `Replace(a, b, comparison)` and
  `Replace(a, b, ignoreCase, culture)` pass the comparison to `stringReplace` (they were
  emitted as `s.replace(a, b, …)`, which ignores it and replaces the first match only).
- **`TimeSpan`, `DateTimeOffset`, `Guid`, `decimal` (#673).** `new TimeSpan(0, 5, 0)` was five
  *months*; the component constructors, `TimeSpan.Zero` and the single-argument `FromDays` …
  `FromMicroseconds` call `timeSpanFromParts` / `timeSpanZero` / `timeSpanFromX`.
  `new DateTimeOffset(…, offset)` is `dateTimeOffset(…)` (it was emitted by name).
  `Guid.Parse(s)` is `UUID.parse(s)`, which lowercases and checks the text, so two spellings
  of one GUID compare equal (it was `UUID.create(s)`, which kept the input's case).
  `decimal.TryParse(s, out d)` is `tryParseDecimal(s, Decimal)` (it reported MS0001).
- **`int.Parse` and friends (#668).** `int.Parse(s)` was emitted as `Int32.parse(s)`, an
  undeclared identifier; `Parse` / `TryParse` of `int`, `uint`, `short`, `ushort`, `byte` and
  `sbyte` (the `string`, provider and `NumberStyles` overloads) and `Parse` of `double`,
  `float` and `bool` call `parseInt32` … `parseBoolean`, which throw `FormatException` and
  `OverflowException` as .NET does. A constant `NumberStyles` outside the supported set reports
  `MS0066`, as for `long`.
- **Default text of `bool`, `double`, `float` (#308).** In interpolation, string concatenation,
  `ToString()` and `string.Join` over a value of those static types, `true` is `True`, `1e-7`
  is `1E-07`, `1e21` is `1E+21` and negative zero is `-0` (the invariant-culture text of
  .NET); the output calls `formatBoolean`, `formatDouble` and `formatSingle`. Output that
  printed a `double` or `bool` through JavaScript's conversion changes: regenerate, and use
  `[Emit]` or `[MapMethod]` where the JavaScript text is wanted. Other types and boxed values
  are untouched. A `decimal` cast to `double` or `float` reads its number (`m.toNumber()`,
  `Math.fround(m.toNumber())`), where 2.x kept the `Decimal` object, so `(double)m + 1`
  concatenated text; `formatDouble` / `formatSingle` throw a `TypeError` for a value that is
  not a `number` instead of printing `Infinity`. The `long?` operand of a `??` whose result
  is a `double` is converted before the fallback (`long? k = 4; double e = k ?? 1.5` prints
  `4`), and a `char` read as a `double` or `float` is its UTF-16 code (`double d = 'a'` is
  `97`; 2.x kept the `"a"` string).
- **`decimal` precision and rounding (#465, part a).** The class generated code imports for
  `decimal` is `Decimal` from `metano-runtime/system/decimal`: decimal.js configured with
  `System.Decimal`'s 29 significant digits and half-to-even rounding (decimal.js's own
  defaults are 20 digits and half up), so `decimal.MaxValue - 1` is exact. Generated imports
  change from `decimal.js` to `metano-runtime/system/decimal`; decimal.js is a dependency of
  `metano-runtime` now, and the compiler no longer adds it to a project's `package.json`.
  A project that declares its own `ExportFromBcl` for `decimal` keeps decimal.js. A quotient
  keeps 29 significant digits where .NET keeps 28 decimal places, and overflow past
  `decimal.MaxValue` does not throw (part b of #465 stays open).

### Calls, arguments and dispatch fixes (wave 3.0, group E1)

- A parameter of a transpiled struct type with the default `default` (`Point p = default`) is
  `p: Point = new Point()` in the callee, and a named call that skips it passes `new Point()`,
  where 2.x wrote `p: Point = undefined` and passed `null` (both fail `tsgo --strict`). Only a
  struct that declares no constructor qualifies; one with a declared or primary constructor keeps
  `undefined` (#676).
- An explicit reference downcast (`(Circle)shape`) types its TypeScript result: a class,
  record or mapped BCL exception target is checked by the new runtime helper `castTo` (`null`
  passes, another type throws `InvalidCastException`), any other target (an interface, a type
  parameter, `string`) is asserted (`o as IMarker`). 2.x emitted the bare operand, which failed
  to type-check at the first member read and let a wrong cast continue with `undefined`
  members. A cast that an earlier `x is T` already guards, and an upcast, keep the bare operand
  (FR-065, #669). A cast whose class import would close a cycle of value imports (inside a
  type the target derives from, or through a third module: `Node.describe` → `Printer.print`
  → `(Leaf)n` with `Leaf : Node`) is asserted (`n as Leaf`) instead of checked, since the
  import would fail when the modules load; such a cast does not throw `InvalidCastException`.
- A static constructor's body, dropped before with no diagnostic, lowers to a class
  `static { }` block that runs after the static fields (FR-066, #426); Dart and `[NoContainer]`
  classes report `MS0001`. A `static readonly` field or static get-only auto-property the static
  constructor writes is emitted without `readonly`, which TypeScript would reject in the block
  (TS2540).
- Overload dispatchers try a derived parameter type before its base (`F(ArgumentException)`
  before `F(Exception)`), and an `object` parameter accepts any value. A class declaring
  `Equals(T)` beside `Equals(object)` (or `ToString()` beside `ToString(string)`) emits one
  dispatched group, `equals` over `equalsOther` / `equalsObj`; a hand-written call to
  `x.equals(...)` that matched the object arm before keeps working, direct C# calls bind the
  fast path (FR-067, #677). `new BigInteger(x)` lowers to `BigInt(x)` instead of
  `new Object(x)`, and a reference to a local function reports `MS0001` instead of printing
  `C.local(...)`.

### ⚠ Defaults, record equality and null guards (baseline FR-059, FR-060, FR-061)

- A target-typed `default` (a local initializer, a conditional arm, a `??` operand, a
  collection element, `default(T)`) lowers to the default of its converted type (`false`,
  `0`, `0n`, the zero enum member) where 2.x printed `undefined` (#627, #372, #612). A struct
  that declares no constructor is `new Point()` there too, as in a `= default` parameter and an
  `OrDefault` / `Find` / `GetValueOrDefault` miss (`new Box<number>()` keeps its type
  arguments); when a field of that struct has no default of its own (a type parameter, a
  tuple, a `DateTime`), the `default` literal still reports `MS0001`, since the field stays
  undefined. A field of type `char`, `Guid` or `BigInteger` without an initializer is
  initialized to `"\u0000"`, `UUID.empty` or `0n` (2.x left it undefined). A type no
  expression spells (a struct that declares a constructor, a tuple, a `[StringEnum]` without a
  zero member) reports `MS0001`. An enum field's implicit initializer is the member whose value is `0`
  (`0 as E` when there is none), not the lowest member; a `[StringEnum]` field without a zero
  member has no initializer (#409).
- The generated record `equals` compares `double` / `float` fields through `valueEquals` (`NaN`
  equals itself). A field whose static type does not say how it compares (a type parameter,
  `object`, an interface, a class) goes through the new runtime `defaultEquals`, .NET's
  `EqualityComparer<T>.Default`: the value's own `equals` (records, `Decimal`, user overrides),
  a `TimeSpan` by length, `NaN` equal to itself, else reference equality, so `Box<TimeSpan>`
  and `Box<decimal>` compare by value and `Box<SomeClass>` / `Box<int[]>` by reference as on
  .NET. A plain (non-record) struct now gets a generated `equals` / `hashCode` over its fields
  (.NET's `ValueType.Equals`) unless it declares its own, so a struct behind an `object` or
  interface field compares by value. A struct's own `Equals(S)` keeps replacing it when it
  implements `IEquatable<S>` (or a transpiled interface's `Equals(S)`), as
  `EqualityComparer<S>.Default` uses it on .NET, so a boxed comparison of that struct also
  reaches it where .NET compares fields; an `Equals(S)` that implements nothing no longer
  replaces the field comparison and reports `MS0063`. A struct whose `Equals(S)` replaces it only
  through a transpiled interface (no `IEquatable<S>`, no `override Equals(object)`) also reports
  `MS0063`: sets, dictionaries and record fields compare through it where .NET compares fields.
  Two methods spelled `equals` by `[Name]` report `MS0001`, and so does any replacing
  declaration spelled `equals` beside a `[Name("equals")]` method (a struct's explicit or
  implicit `IEquatable<S>.Equals`, a record's own `Equals(R)`), or a replacing `Equals` renamed by
  its own `[Name]` beside one. A struct's explicit
  `IEquatable<T>.Equals` with `T` other than the struct is now emitted as a checked overload of
  its `equals` (`equalsO` behind a runtime check); two explicit `IEquatable<T>.Equals` that claim
  one name are both dropped with an `MS0001` warning, as is one whose name a public method with
  the same parameters holds; record structs included. A kept explicit `Equals(S)` beside another
  `Equals` overload also answers `a.Equals(b)` and `object.Equals(a, b)`, where .NET compares
  the fields. Known limitation, as in 2.x: a boxed
  comparison of a struct with only `Equals(S)` against `null` or a foreign value reaches its body
  unguarded. A user method spelled like a
  synthesized member (`Equals(T other, double tol)`, `HashCode(int seed)`, a record's
  `With(int a)`, or a lone method whose `[Name]` is `equals` / `hashCode` / `with`) now shares
  the name: the synthesized member joins its overload group, the
  dispatcher keeps `equals` / `hashCode` / `with`, the synthesized member's fast path is
  `equalsByValue` / `hashCodeByValue` / `withByValue`, and C# calls bind statically to the fast
  paths (spec 013 FR-038–FR-045). An overload a dispatcher cannot tell from the synthesized
  member reports `MS0063`; one that implements an interface member reports `MS0001` as an
  error, as does a field or property emitted as `equals`. A derived record's output changes when
  its base starts to join, so consumers of a package must re-transpile. Known limitation: a
  foreign argument a user overload accepts takes that overload through the dispatcher
  (`object.Equals(a, 1.0)` with a user `Equals(double)`), where .NET calls `Equals(object)`. An array in a `T`, `object` or
  interface position compares element by element, so a tuple there compares by value as on
  .NET; a C# array there also compares element-wise where .NET compares the reference, as in
  2.x (the run time cannot tell a tuple from an array). Fields of a known class type, which 2.x compared structurally,
  now compare by reference unless the class declares `Equals` (#674). The `ThrowIfEqual` /
  `ThrowIfNotEqual` guards now admit sealed generic records and records with a `double` /
  `float` field.
- The null guard of a string concatenation, an interpolation hole, a list pattern's subject
  and an exception's `message` follows the declared type of the operand, not the optimistic
  flow state: `"a" + s! + "b"` and a field checked and then cleared by a call keep
  `s ?? ""`, and nullable-disabled code guards every reference operand, so its output gains
  `?? ""` where 2.x printed `null` (#649). Known limitation: an `[Emit]` template that
  produces a never-nullish expression (`typeof $0`) and returns a `string` in nullable-disabled
  code gets the guard, which tsgo rejects as TS2869.

### ⚠ User-defined operators and conversions run at their use sites (baseline FR-077, FR-079; #599)

- Every application of a user-defined operator calls its type's static helper: `a + b` is `Money.__add(a, b)`, `-a` is `Money.__negate(a)`, a dispatched group calls the fast path C# resolved (`Vec.__multiplyDoubleVec(2, v)`, a branded type its companion function `Ticks.__addTicksInt64`), and a type read only from metadata calls the dispatcher. They printed the JavaScript operator on the objects (`a + b` concatenated, `-a` gave `NaN`).
- `x += y` stores `x = Money.__add(x, y)` and `x++` stores `x = Money.__increment(x)`, evaluating the target once; they called the instance helper (`x = x.$add(y)`) or printed `x++` on the object.
- Every user-defined conversion runs: `Money m = 7` is `Money.__implicitFromInt32(7)`, `(long)m` is `Money.__toInt64(m)`, `decimal d = m` calls `Money.__implicitToDecimal(m)`, a `foreach (Money m in ints)` variable converts each element, and a condition over `implicit operator bool` calls it. They passed the operand unchanged.
- Lifted operators and conversions over `Nullable<T>` yield `null` (or `false` for a relational operator); a lifted `==` / `!=` compares `null` as C# does. A test against a constant `null` (`x == null`) stays a plain null check.
- A user `true` / `false` operator in a condition or `&&` / `||`, a C# 14 instance compound or increment operator and an operator of a `[PlainObject]` type report `MS0001` in TypeScript.
- Dart output does not change.

### ⚠ Operator helpers and conversion statics are renamed (baseline FR-078; #600, #599)

- Each conversion operator is its own static, named by its kind, direction and converted type,
  with no dispatcher: `__toInt32` / `__fromInt32` for an explicit conversion,
  `__implicitToInt32` / `__implicitFromInt32` for an implicit one, `__checkedToInt32` for a
  `checked` one (`implicit operator Money(int c)` → `Money.__implicitFromInt32`,
  `explicit operator long(Money m)` → `Money.__toInt64`). A conversion without `[Name]` used to
  emit nothing; a `[Name("toInt")]` names that one conversion (`__toInt`), not its group, and
  the old `__toInt` dispatcher and `$toInt` instance helper are gone. Switching a conversion
  between implicit and explicit renames its static.
- Unary `-` and `+` are `__negate` / `__plus` (and `$negate()` / `$plus()`), no longer
  `__subtract` / `__add`; `++`, `--`, `>>>` and `checked` operators get `__increment`,
  `__decrement`, `__shiftRightUnsigned` and `__checkedAdd`-style helpers.
- An operator declared for its right operand (`operator +(int a, Meters m)`) no longer has an
  instance form (`$add`), which passed `this` as the left operand; an operator group's instance
  dispatcher keeps only the overloads whose left operand is the type.
- A `[Branded]` / `[InlineWrapper]` companion uses the same names (`Qty.__add`,
  `Qty.__implicitFromInt32`, and exported per-overload fast paths such as
  `Ticks.__addTicksInt64`) instead of `op_Addition` / `op_Implicit`. Every conversion is
  emitted, the identity unwrap to the underlying primitive included
  (`Slug.__implicitToString(s)` returns `s`), so a package that sees the type only through
  metadata names the same function.
- A conversion spells a converted type by its CLR name, as method fast paths do
  (`[Name("Cash")] class Money` → `__implicitFromMoney(m: Cash)`).
- Every conversion is declared, so one to a type the target neither emits nor maps
  (`implicit operator System.Text.StringBuilder(Vec v)`) now emits
  `__implicitToStringBuilder(v: Vec): StringBuilder` and fails `tsc` with `TS2304`, where nothing
  was emitted before; put `[Ignore]` on that conversion.
- A derived class that redeclares an operator or a conversion of its emitted base declares its
  static (and instance form) `override` (`static override __toInt32`), which fixes `TS4114`.
- The statics of a generic type re-declare its type parameters (`static __add<T>(...)`),
  which fixes `TS2302`.

## 2.10.1

_2026-11-03_

### 🐛 Bug Fixes

* apply review notes to the compiler-version cache key ([#433](https://github.com/danfma/metano/issues/433)) ([33d4dc8](https://github.com/danfma/metano/commit/33d4dc8e26bb8c0a2e4c16ff4ba2e7d09f89e9d6))
* regenerate output when the Metano version changes ([#433](https://github.com/danfma/metano/issues/433)) ([dac736e](https://github.com/danfma/metano/commit/dac736e0efb2f31022f5b398450ea418766768c4))

## 2.10.0

_2026-11-03_

### ✨ Features

* dispatch polymorphic JSON in the runtime ([#268](https://github.com/danfma/metano/issues/268)) ([c07d251](https://github.com/danfma/metano/commit/c07d251795ea28b90f03d46f402e27b047f739de))

### 🐛 Bug Fixes

* align misplaced JSON metadata errors with STJ ([#268](https://github.com/danfma/metano/issues/268)) ([30cfa36](https://github.com/danfma/metano/commit/30cfa360575b2e866cebd7c902c09fd8079dc060))
* apply review notes to the JSON wire order and limits ([#268](https://github.com/danfma/metano/issues/268)) ([7faed2a](https://github.com/danfma/metano/commit/7faed2a2b841ccef424f39769d8a6a41a87bc6d7))
* keep a pending $values misplaced on an ignore-unrecognized abstract base ([#268](https://github.com/danfma/metano/issues/268)) ([74b692c](https://github.com/danfma/metano/commit/74b692cf139d439ed1ba50db0d0b4c36f87a0b71))
* match STJ for out-of-order $values metadata ([#268](https://github.com/danfma/metano/issues/268)) ([00a8541](https://github.com/danfma/metano/commit/00a8541d16bdaf6ae687a6f9e958b672901aafa3))
* reject an out-of-order tag on a concrete polymorphic base ([#268](https://github.com/danfma/metano/issues/268)) ([24f5500](https://github.com/danfma/metano/commit/24f5500357b0745e5ad4a4b2900dea5545e20fb5))
* write JSON derived-first and report runtime errors as JsonException ([#268](https://github.com/danfma/metano/issues/268)) ([729984d](https://github.com/danfma/metano/commit/729984d8f7ddcec7f6a8605e83a9406404673c67)), closes [#425](https://github.com/danfma/metano/issues/425)

### 📝 Documentation

* note the source condition requirement and NuGet registration delay ([9417adb](https://github.com/danfma/metano/commit/9417adb560befd040996ccf0bd617802e87adfeb))

## 2.9.0

_2026-11-03_

### ✨ Features

* let generated packages name their source export condition ([#424](https://github.com/danfma/metano/issues/424)) ([6236f8e](https://github.com/danfma/metano/commit/6236f8e930891f6d74a9df27b00fcd592d15a801))

### 🐛 Bug Fixes

* admit library bases and closed generic types in the SerializerContext closure ([#268](https://github.com/danfma/metano/issues/268)) ([a66fbb5](https://github.com/danfma/metano/commit/a66fbb5894c6faa7d40057d36e9855d42827ceb4))
* dedupe only redeclared JSON properties and reject unreachable generic arguments ([#268](https://github.com/danfma/metano/issues/268)) ([67d16d2](https://github.com/danfma/metano/commit/67d16d21b6e682ccfc040322912d0c1188ad224d))
* drop a stale source condition only on a rename ([#424](https://github.com/danfma/metano/issues/424)) ([9ab8fe5](https://github.com/danfma/metano/commit/9ab8fe50eb0066f8a3be493507c796c818aa5514))
* hide a base JSON property only under an ignored override ([#268](https://github.com/danfma/metano/issues/268)) ([1d6a2bb](https://github.com/danfma/metano/commit/1d6a2bbfaa9f7f4e92ffa6a44f0a2827033688f7))
* hoist module-local nested types and keep their names TypeScript-only ([#412](https://github.com/danfma/metano/issues/412)) ([c5c8478](https://github.com/danfma/metano/commit/c5c84780c5f3dbaaf74cc0737a0bc94d9163554c))
* keep non-public nested types out of the companion exports ([#412](https://github.com/danfma/metano/issues/412)) ([7a33475](https://github.com/danfma/metano/commit/7a33475843cecb31d577dcfd6cccede76a59f01a))
* name module-local guards after their declared name ([#412](https://github.com/danfma/metano/issues/412)) ([1b3c59d](https://github.com/danfma/metano/commit/1b3c59d484a16d44832bc761a55cdc974b0e7998))
* place module-local nested types by their load-time dependencies ([#412](https://github.com/danfma/metano/issues/412)) ([73607dd](https://github.com/danfma/metano/commit/73607dd43176401a8d417d896aa2a0ac20df606c))

### 📝 Documentation

* state exactly which source condition a rename replaces ([#424](https://github.com/danfma/metano/issues/424)) ([bfde7a2](https://github.com/danfma/metano/commit/bfde7a2f48aa69b564c877edd10c2f7b1e464dc8))

## 2.8.0

_2026-11-03_

### ✨ Features

* deserialize branded values through their [JsonFactory] ([#269](https://github.com/danfma/metano/issues/269)) ([0069938](https://github.com/danfma/metano/commit/0069938dbf5baaf6c0f5ba4a586af3ab8fb99eb3))
* emit value roots in the generated SerializerContext ([#270](https://github.com/danfma/metano/issues/270)) ([a6485d8](https://github.com/danfma/metano/commit/a6485d838e504419c33ac6c01bf989f547842600))

### 🐛 Bug Fixes

* address review findings on the operator lowering ([#323](https://github.com/danfma/metano/issues/323)) ([63c6092](https://github.com/danfma/metano/commit/63c6092b4707c29d7114e546fbc5ac90e3ff10da))
* apply review notes to the SerializerContext value roots ([#270](https://github.com/danfma/metano/issues/270)) ([5154e97](https://github.com/danfma/metano/commit/5154e97894cdbfd2e1fcfbb6976cf92937c562dd))
* clarify the body-export diagnostic and pin captured field naming ([#390](https://github.com/danfma/metano/issues/390)) ([2da05e1](https://github.com/danfma/metano/commit/2da05e196d848e23aa914c8ac953c68ddb591f2d))
* close switch-statement and is-designator scoping gaps ([#317](https://github.com/danfma/metano/issues/317)) ([de60f35](https://github.com/danfma/metano/commit/de60f35f08102cc1c0d263bacae1e2679101e8cd))
* compare nested and nullable tuples by value ([#331](https://github.com/danfma/metano/issues/331)) ([08c42f0](https://github.com/danfma/metano/commit/08c42f0ba03867c87755a63909af415c5ee0f787))
* confine tuple equality lowering to tuple receivers ([#331](https://github.com/danfma/metano/issues/331)) ([0752195](https://github.com/danfma/metano/commit/07521950132215c12ea0adaf8f6f81d9da0c8d2e))
* decide per-class storage from the property alone and lower compound writes ([#341](https://github.com/danfma/metano/issues/341)) ([9dfe8ad](https://github.com/danfma/metano/commit/9dfe8ad976d80306e773de01e04bb8c791271b8a)), closes [#363](https://github.com/danfma/metano/issues/363)
* declare metano-runtime as a peer dependency of generated packages ([#411](https://github.com/danfma/metano/issues/411)) ([b1adb3f](https://github.com/danfma/metano/commit/b1adb3f7244b5221856b9b5cd51d8499e93dc29d))
* detect library auto-properties from compiled accessors and cover hiding properties ([#341](https://github.com/danfma/metano/issues/341)) ([01bfcd4](https://github.com/danfma/metano/commit/01bfcd424ee23b914ad58ce3d07454293e0c648d)), closes [#363](https://github.com/danfma/metano/issues/363)
* fold tuple equality only for arguments that cannot hold the tuple ([#331](https://github.com/danfma/metano/issues/331)) ([a582f88](https://github.com/danfma/metano/commit/a582f88fa6bf3b330a4bbff57dac4b8d97712ca0))
* forward inherited accessors across override chains and respect an ancestor ToJSON ([#341](https://github.com/danfma/metano/issues/341)) ([f1a1c62](https://github.com/danfma/metano/commit/f1a1c6226374d32a1381c4920b38eff510405b12)), closes [#363](https://github.com/danfma/metano/issues/363)
* give overridden auto-properties per-class backing fields ([#341](https://github.com/danfma/metano/issues/341)) ([0fb3913](https://github.com/danfma/metano/commit/0fb39137f68cd3133d4d322a83609bb506612852)), closes [#363](https://github.com/danfma/metano/issues/363)
* ignore non-emitted siblings when checking the factory's TS name ([#269](https://github.com/danfma/metano/issues/269)) ([28786e0](https://github.com/danfma/metano/commit/28786e0c9d51fa959cc32634f7d8e7f1989b263b))
* ignore skipped ToJSON methods when deciding toJSON synthesis ([#341](https://github.com/danfma/metano/issues/341)) ([368c495](https://github.com/danfma/metano/commit/368c49556b5be0a83871702210fba61b5c757984)), closes [#363](https://github.com/danfma/metano/issues/363)
* keep ObjectArgs keys and null-safe decimal conversion in the operator lowering ([#323](https://github.com/danfma/metano/issues/323)) ([e0710c8](https://github.com/danfma/metano/commit/e0710c870a42589838b0cd93277caeef6aa1152a))
* keep tuple equality for convertible and generic arguments ([#331](https://github.com/danfma/metano/issues/331)) ([221fd5f](https://github.com/danfma/metano/commit/221fd5f2b5ba744c9e5fac39a3d706f36bf736ca))
* limit the computed-read capture to is expressions and type hoisted locals ([#317](https://github.com/danfma/metano/issues/317)) ([af8bce6](https://github.com/danfma/metano/commit/af8bce674e184da68160c8555bfce90e7ee86c7d))
* lower boolean logic, nullable increments and related operators ([#323](https://github.com/danfma/metano/issues/323)) ([23b4a7c](https://github.com/danfma/metano/commit/23b4a7c8cb0683250e4fa0f0f1a15ef6993ac1cf))
* name parameters and module variable reads through the same policy ([#390](https://github.com/danfma/metano/issues/390)) ([e1f7ba4](https://github.com/danfma/metano/commit/e1f7ba4dcb5316ee0630173338eb6f3809de6a7f))
* read hash-set JSON as an array like the array converter ([#270](https://github.com/danfma/metano/issues/270)) ([5a7570e](https://github.com/danfma/metano/commit/5a7570eae8acd6bd41accb25eee164ebe070404a))
* refresh the generated runtime peer and pin the release version ([#411](https://github.com/danfma/metano/issues/411)) ([fdffc21](https://github.com/danfma/metano/commit/fdffc21e8b4f47442af708edd95703d7067826d1))
* regenerate every sample in the local targets gate ([4d3c5fd](https://github.com/danfma/metano/commit/4d3c5fd426bd8ac3fb251df83b8e2812582b1208))
* rename locals whose emitted names collide ([#398](https://github.com/danfma/metano/issues/398)) ([b49c46e](https://github.com/danfma/metano/commit/b49c46e2691c4dec197de5bc85292a4ce1d716e4))
* require public package factories and apply review notes ([#269](https://github.com/danfma/metano/issues/269)) ([f9feb93](https://github.com/danfma/metano/commit/f9feb93c59a570465feeac9bfbe429b3e0d1dccd))
* route every local binding through one naming decision ([#390](https://github.com/danfma/metano/issues/390)) ([d51f613](https://github.com/danfma/metano/commit/d51f613232872ec9ab2908e7c91e84fe6296104b))
* store moved initializers to the backing field and forward inherited accessors ([#341](https://github.com/danfma/metano/issues/341)) ([127aeee](https://github.com/danfma/metano/commit/127aeee19e1d71ef185a10aa97e174b3d364c775)), closes [#363](https://github.com/danfma/metano/issues/363)
* thread the bridge context through boolean logic lowering ([#323](https://github.com/danfma/metano/issues/323)) ([8a5e728](https://github.com/danfma/metano/commit/8a5e728dfa7314ccbb7bf10f92866b7efdb9fa81))
* use one emitted name for const locals and their reads ([#390](https://github.com/danfma/metano/issues/390)) ([e44ad16](https://github.com/danfma/metano/commit/e44ad1683e4eafdf7c8f49e9ca43a0cc368dec6e))

### ♻️ Refactor

* apply review feedback to the designator scoping fix ([#317](https://github.com/danfma/metano/issues/317)) ([e8c61dd](https://github.com/danfma/metano/commit/e8c61dde73c32d26eacadd2aeff5fe091c732895))
* apply review feedback to the operator lowering ([#323](https://github.com/danfma/metano/issues/323)) ([bd33234](https://github.com/danfma/metano/commit/bd33234b8aa9f3e4ecc4d8a9478616f6dbcd2c8c))
* apply review notes to the capture-scan tidy ([#332](https://github.com/danfma/metano/issues/332)) ([0b6a167](https://github.com/danfma/metano/commit/0b6a16735878aa62f84c66e28bdc595e71963b20))
* keep tuple-literal purity local to the tuple equality fold ([#331](https://github.com/danfma/metano/issues/331)) ([074d980](https://github.com/danfma/metano/commit/074d98072b1243a00ff118a8ccf0bc988f69bc28))
* lower tuple value equality through a dedicated IR node ([#331](https://github.com/danfma/metano/issues/331)) ([54bd246](https://github.com/danfma/metano/commit/54bd2468f1fb4c4fbade744754f2d97d7ef4136d))
* order the runtime peer helpers and drop an unused fallback ([#411](https://github.com/danfma/metano/issues/411)) ([d5a5088](https://github.com/danfma/metano/commit/d5a508804496f035369228485389cc4e9f28ee24))
* pin parameter naming at every binding site ([#390](https://github.com/danfma/metano/issues/390)) ([261688d](https://github.com/danfma/metano/commit/261688d583d9fc1342a297a5a77fa961b4bfdbf6))
* share the subject capture and finish the lowering rename ([#317](https://github.com/danfma/metano/issues/317)) ([d727f0d](https://github.com/danfma/metano/commit/d727f0d2ae0740090fe9a4d6771ccdb9940cd263))
* thread one bridge context through the TS lowering ([#388](https://github.com/danfma/metano/issues/388)) ([03aa053](https://github.com/danfma/metano/commit/03aa05377ea0e6a3a8e23024abd33610e230f69a))
* tidy the per-class backing field implementation ([#388](https://github.com/danfma/metano/issues/388)) ([56e4934](https://github.com/danfma/metano/commit/56e49348c4710101143984fb5b263682f10a9895)), closes [#383](https://github.com/danfma/metano/issues/383)
* tidy the primary-constructor capture scan and converge the write-target checks ([#332](https://github.com/danfma/metano/issues/332)) ([6eced8c](https://github.com/danfma/metano/commit/6eced8c33142ceacfc709af48b1335df6b884943))

### 📝 Documentation

* specify value-to-string formatting parity for bool and floating point ([#308](https://github.com/danfma/metano/issues/308)) ([7512957](https://github.com/danfma/metano/commit/7512957d2baa722f40389174533df8042dbca030)), closes [#323](https://github.com/danfma/metano/issues/323)

## 2.7.2

_2026-11-02_

### 🐛 Bug Fixes

* assign positional overrides and emit abstract properties without storage ([#336](https://github.com/danfma/metano/issues/336)) ([b6b363d](https://github.com/danfma/metano/commit/b6b363d9bbd274db3265edcafa26f51fdd4e70b6)), closes [#324](https://github.com/danfma/metano/issues/324)
* bound package root discovery to the workspace ([#334](https://github.com/danfma/metano/issues/334)) ([5609a99](https://github.com/danfma/metano/commit/5609a99fab69f96a1b04a23c78a821757acfd189))
* call the shared Dart transpile helper in the merged Dart tests ([ae36abf](https://github.com/danfma/metano/commit/ae36abf1c174f6de8e2337a7d605a620ff5632d2)), closes [#336](https://github.com/danfma/metano/issues/336) [#324](https://github.com/danfma/metano/issues/324) [#337](https://github.com/danfma/metano/issues/337)
* cast null initializers of nullable locals to the declared type ([#364](https://github.com/danfma/metano/issues/364)) ([c916474](https://github.com/danfma/metano/commit/c916474d4a05f937c843b5b2a0362541ad8abe77))
* cover field initializers and constructor defaults in Dart body imports ([#367](https://github.com/danfma/metano/issues/367)) ([1e11fb0](https://github.com/danfma/metano/commit/1e11fb004f3a202f9ba9adbe46763c35709ab32f))
* drop the explicit Invoke on delegates with a [This] parameter ([#362](https://github.com/danfma/metano/issues/362)) ([c1494ea](https://github.com/danfma/metano/commit/c1494ea0e62b2ff2ea47ae967d51a8d148e227b6))
* drop the MSBuild stamp when the package root is refused ([#334](https://github.com/danfma/metano/issues/334)) ([cbda4e7](https://github.com/danfma/metano/commit/cbda4e7a0170dc3b2b7d5a07e4099f67df7ea30e))
* emit nullable params parameters as array-typed rest parameters ([#329](https://github.com/danfma/metano/issues/329)) ([b2411bd](https://github.com/danfma/metano/commit/b2411bda575151e81d580a2ac77c6fe4490f73a1)), closes [#320](https://github.com/danfma/metano/issues/320)
* import extension libraries called on delegates in Dart ([#367](https://github.com/danfma/metano/issues/367)) ([809b4b2](https://github.com/danfma/metano/commit/809b4b22b781a34672e04320c7e576cd64d0b956))
* keep the declared type of nullable locals initialized to null ([#364](https://github.com/danfma/metano/issues/364)) ([1dc6f8a](https://github.com/danfma/metano/commit/1dc6f8ae5ca630f1ca61595fd206025e62323c91))
* keep the member access when invoking a delegate-typed member ([#337](https://github.com/danfma/metano/issues/337)) ([de2f55c](https://github.com/danfma/metano/commit/de2f55c30426b6cce0e3a5dcd390e66e19986fd5))
* lower extended case sub-patterns and string BCL members correctly ([#324](https://github.com/danfma/metano/issues/324)) ([8959d18](https://github.com/danfma/metano/commit/8959d1859e1fdf53b92e7e6c25b7ed5ae7203a1c))
* match overridden properties by their generic definition ([#366](https://github.com/danfma/metano/issues/366)) ([324a0df](https://github.com/danfma/metano/commit/324a0dfc85f4b72b3257b7892b1c1140fc7288cc))
* never take the directory shared with the project as package root ([#334](https://github.com/danfma/metano/issues/334)) ([59ed4f8](https://github.com/danfma/metano/commit/59ed4f8d639982ec217bc063a21732c0ea59ee19))
* point the MS0044 message at the documented rules ([#334](https://github.com/danfma/metano/issues/334)) ([f218ff4](https://github.com/danfma/metano/commit/f218ff47af5fa6d779bc56859c8381b6a3a4fcea))
* prefer repository markers and fold the refusal into the reconciler ([#334](https://github.com/danfma/metano/issues/334)) ([04d2e2f](https://github.com/danfma/metano/commit/04d2e2fb495d0f89aa01a5721adcea28669bc026))
* refuse an output unrelated to the project without a package.json ([#334](https://github.com/danfma/metano/issues/334)) ([7b36d5b](https://github.com/danfma/metano/commit/7b36d5b13b500eeb3a78831629cc094946509376))
* report constructors that read overridable properties ([#366](https://github.com/danfma/metano/issues/366)) ([7a29820](https://github.com/danfma/metano/commit/7a29820fe40e60886c3d10135d0ea1e3135e6b26))
* spread params arrays forwarded through constructor initializers ([#365](https://github.com/danfma/metano/issues/365)) ([ad6f367](https://github.com/danfma/metano/commit/ad6f3674c9583b601f7500691322ac1b8683115f))

### ♻️ Refactor

* address review notes on the [#324](https://github.com/danfma/metano/issues/324) fix ([#324](https://github.com/danfma/metano/issues/324)) ([2da0758](https://github.com/danfma/metano/commit/2da0758fce8878864b0e2f609c83c0b3a495a0f6))
* keep the iteration bridge free of Roslyn diagnostics ([#329](https://github.com/danfma/metano/issues/329)) ([9ad9bab](https://github.com/danfma/metano/commit/9ad9bab3c253cfda683c6e6e2b33a7da31cb69da))
* share the droppable delegate-invoke predicate ([#337](https://github.com/danfma/metano/issues/337)) ([b37a310](https://github.com/danfma/metano/commit/b37a310464b9f99af2ef540b01ea62ed55346b6e))
* simplify the unmapped-static report and export keys ([#324](https://github.com/danfma/metano/issues/324)) ([438e83b](https://github.com/danfma/metano/commit/438e83bbeec6e9d09039dc7fe1b8faef5ec6e5f2))
* tidy the hiding check and its tests after review ([#336](https://github.com/danfma/metano/issues/336)) ([4d6d4e4](https://github.com/danfma/metano/commit/4d6d4e4f986640f9c460d465569fe09e4124e076))
* tighten the [#324](https://github.com/danfma/metano/issues/324) fix after review ([#324](https://github.com/danfma/metano/issues/324)) ([20c7516](https://github.com/danfma/metano/commit/20c75167f5680272e342bea34cee7890cab78cfd))

### 📝 Documentation

* add specification for runtime collections and type descriptors ([#335](https://github.com/danfma/metano/issues/335)) ([0f6a860](https://github.com/danfma/metano/commit/0f6a8601ba6320be51a6f37d0d6b2a21dc90baf4))

## 2.7.1

_2026-11-01_

### 🐛 Bug Fixes

* decide primary-ctor promotion once per type and never promote a written parameter ([#254](https://github.com/danfma/metano/issues/254)) ([f60a70b](https://github.com/danfma/metano/commit/f60a70b51617a4aa00aa3ee3938e65df2cbe714c))
* emit static properties and containerless module fields ([#314](https://github.com/danfma/metano/issues/314)) ([a1e9314](https://github.com/danfma/metano/commit/a1e931461998a9dd699f939db5321f9923337c1c))
* give written and divergent primary-ctor parameters their own mutable storage ([#254](https://github.com/danfma/metano/issues/254)) ([d9efbcd](https://github.com/danfma/metano/commit/d9efbcde0c43c9c40c4d3e262f7c09a94934f2d6))
* iterate IEnumerable implementations and transpile custom init accessors ([#320](https://github.com/danfma/metano/issues/320)) ([b6e33ed](https://github.com/danfma/metano/commit/b6e33edcc00de221cc83ea5e3cf871940d2ec536))
* keep a written positional record parameter promoted ([#254](https://github.com/danfma/metano/issues/254)) ([ac91e47](https://github.com/danfma/metano/commit/ac91e47f36b2d3a5a3815b65e4e41cd61387ca7a))
* keep C# reference equality and tuple semantics in equality lowering ([#254](https://github.com/danfma/metano/issues/254)) ([a72dfb1](https://github.com/danfma/metano/commit/a72dfb1d2242c97a64ee4bc3bd1c9fc67e171f07))
* keep tuple and promoted-parameter lowering sound against divergent operands ([#254](https://github.com/danfma/metano/issues/254)) ([3547daa](https://github.com/danfma/metano/commit/3547daa9f7fb79b7dc22f651e0e67cbbafe30c25))
* lower record and tuple value equality, hash codes and primary-ctor initializers ([#254](https://github.com/danfma/metano/issues/254)) ([335a6c6](https://github.com/danfma/metano/commit/335a6c629eb6ab93183ef6becd9dde8006bc52bd)), closes [#314](https://github.com/danfma/metano/issues/314)
* read promoted primary-ctor parameters and compare tuples in object.Equals ([#254](https://github.com/danfma/metano/issues/254)) ([45f1f5d](https://github.com/danfma/metano/commit/45f1f5d0d2150b455527f29ebe09f5c733b6cd3e))
* reject module-variable uses that ES modules cannot keep ([#314](https://github.com/danfma/metano/issues/314)) ([23ce3a9](https://github.com/danfma/metano/commit/23ce3a94dad9d011908eedbc138e4885aab3b792))
* resolve enumeration contracts through Roslyn and bridge hand-written enumerators ([#320](https://github.com/danfma/metano/issues/320)) ([b952cb7](https://github.com/danfma/metano/commit/b952cb72bc0c7af12b938d574207350ef3df2aaf))
* stop declaring an enumerator with its own next as an Iterator ([#320](https://github.com/danfma/metano/issues/320)) ([3996e67](https://github.com/danfma/metano/commit/3996e67bd341aca5708dd9f88ff4c6888eed1525))
* throw on duplicate Dictionary.Add keys and initialize required and struct members ([#320](https://github.com/danfma/metano/issues/320)) ([4ac3859](https://github.com/danfma/metano/commit/4ac38590568e489e2d8e0e5200858964097bce5b)), closes [#291](https://github.com/danfma/metano/issues/291)

### ♻️ Refactor

* name the record promotion tests after their behavior ([#254](https://github.com/danfma/metano/issues/254)) ([e14e7e1](https://github.com/danfma/metano/commit/e14e7e16d5b2059e6fe01d20afba733922e040e0)), closes [#332](https://github.com/danfma/metano/issues/332)
* share the promotion candidate lookup and tighten the promotion tests ([#254](https://github.com/danfma/metano/issues/254)) ([1fc1763](https://github.com/danfma/metano/commit/1fc176329d57f61613834e41ac42786bebcbb597)), closes [#331](https://github.com/danfma/metano/issues/331)
* tidy the promoted-parameter read and the tuple object.Equals entry ([#254](https://github.com/danfma/metano/issues/254)) ([c8da097](https://github.com/danfma/metano/commit/c8da0973410d031e97fd43525a39d51b3f547634))

### 📝 Documentation

* apply maintainer decisions to the C# unions specification ([#304](https://github.com/danfma/metano/issues/304)) ([5012eb5](https://github.com/danfma/metano/commit/5012eb579ee9b38f1e2041d3df23e46ef4f17906)), closes [#298](https://github.com/danfma/metano/issues/298) [#239](https://github.com/danfma/metano/issues/239)
* apply maintainer decisions to the polymorphic json specification ([#268](https://github.com/danfma/metano/issues/268), [#269](https://github.com/danfma/metano/issues/269), [#270](https://github.com/danfma/metano/issues/270)) ([2df3b26](https://github.com/danfma/metano/commit/2df3b266ef2a89f490ca8b43485e8b28ca2556ee))
* close critic gaps in the polymorphic json specification ([#268](https://github.com/danfma/metano/issues/268), [#269](https://github.com/danfma/metano/issues/269), [#270](https://github.com/danfma/metano/issues/270)) ([4a0e087](https://github.com/danfma/metano/commit/4a0e087f0a1a4944423ff082773aa3b96059adfe))
* close review gaps in the C# unions specification ([#304](https://github.com/danfma/metano/issues/304)) ([49ef112](https://github.com/danfma/metano/commit/49ef11294a92f16d1022b8df44a9f970ee214632)), closes [#278](https://github.com/danfma/metano/issues/278)
* record where TS-shaped lowerings belong ([#320](https://github.com/danfma/metano/issues/320)) ([16d6d5a](https://github.com/danfma/metano/commit/16d6d5ab8d6ff43bce8b804812cfef025fabbb47))
* specify C# 15 union declarations ([#304](https://github.com/danfma/metano/issues/304)) ([6f27a4c](https://github.com/danfma/metano/commit/6f27a4c261f643a7f8ac169ffbcf81b686d283dc))
* specify STJ-faithful polymorphic JSON, branded factories and value roots ([#268](https://github.com/danfma/metano/issues/268), [#269](https://github.com/danfma/metano/issues/269), [#270](https://github.com/danfma/metano/issues/270)) ([98ec36e](https://github.com/danfma/metano/commit/98ec36e850a57ee2ac2f7d82b4cbb8c48be8e8e6)), closes [#278](https://github.com/danfma/metano/issues/278)

## 2.7.0

_2026-11-01_

### ✨ Features

* add an opt-in exports subpath root to EmitPackage ([#267](https://github.com/danfma/metano/issues/267)) ([c5b8583](https://github.com/danfma/metano/commit/c5b8583351dc5d8befd81456b18da7bcbbde7d92)), closes [package.json#exports](https://github.com/danfma/package.json/issues/exports)

### 🐛 Bug Fixes

* apply BCL mappings through optional chains ([#248](https://github.com/danfma/metano/issues/248)) ([40472d4](https://github.com/danfma/metano/commit/40472d4d8b9c891eae69a43654586f2dab8434a4))
* bind a null-conditional receiver that reads an enclosing placeholder ([#248](https://github.com/danfma/metano/issues/248)) ([648ade9](https://github.com/danfma/metano/commit/648ade9e0c5452f32f7b2bfdafd87ebb4d10a525)), closes [#256](https://github.com/danfma/metano/issues/256)
* bind arguments read before a dropped side effect in constructor mappings ([#254](https://github.com/danfma/metano/issues/254)) ([bd252df](https://github.com/danfma/metano/commit/bd252dfe4c01ad72b325655377917ad309ed01c1))
* build every TypeScript IIFE through one async-aware helper ([#248](https://github.com/danfma/metano/issues/248)) ([95e8dc9](https://github.com/danfma/metano/commit/95e8dc9a8fffa3e9b564462c2efd779f7f73c731))
* classify runtime type tests once for is and as ([#279](https://github.com/danfma/metano/issues/279)) ([8a3eac7](https://github.com/danfma/metano/commit/8a3eac7ba3196da44100f92192253f2b787b9848))
* close remaining MS0013 gaps for patterns and member initializers ([#277](https://github.com/danfma/metano/issues/277)) ([7ff7544](https://github.com/danfma/metano/commit/7ff7544ac8198edb46b1a9acd1a96cfd66c0248b)), closes [#247](https://github.com/danfma/metano/issues/247)
* collapse branded value reads and keep static overloads in branded companions ([#245](https://github.com/danfma/metano/issues/245)) ([87d414d](https://github.com/danfma/metano/commit/87d414dd4ce9264e9d97f4221a4666decc5367c6))
* correct JsTuple type tests, reserved-word member access and inherited JSON properties ([#253](https://github.com/danfma/metano/issues/253)) ([4c1fd32](https://github.com/danfma/metano/commit/4c1fd32bd315b55b019e1df88a81ab523a53bb58))
* derive SerializerContext getter names from one helper ([#250](https://github.com/danfma/metano/issues/250)) ([864e1ad](https://github.com/danfma/metano/commit/864e1ad270318e69401fe9aaae62fcab49427588))
* detect missing compiler tool and add source export condition ([#241](https://github.com/danfma/metano/issues/241)) ([fdfc258](https://github.com/danfma/metano/commit/fdfc258ee955d11e5d73815406f0017afcef774b))
* drop the unresolvable compiler peer dependency from metano-runtime ([#249](https://github.com/danfma/metano/issues/249)) ([d5b5701](https://github.com/danfma/metano/commit/d5b5701a57a05c226df181507f3c0a5d2b684910))
* emit nested types of every accessibility in companion namespaces ([#264](https://github.com/danfma/metano/issues/264)) ([0de7f9a](https://github.com/danfma/metano/commit/0de7f9a601c8290997df9ba9f94b171b3a3c17bb))
* emit user exception classes with their full body ([#246](https://github.com/danfma/metano/issues/246)) ([d94e79b](https://github.com/danfma/metano/commit/d94e79be1fa7721ae05254fec9db20e8260ef724))
* escape control characters in printed TypeScript string literals ([#266](https://github.com/danfma/metano/issues/266)) ([dcbcadc](https://github.com/danfma/metano/commit/dcbcadc38a652931130a334bba938c700415f4fa)), closes [#254](https://github.com/danfma/metano/issues/254)
* escape interpolated strings and map BCL collection constructors ([#254](https://github.com/danfma/metano/issues/254)) ([0d121a8](https://github.com/danfma/metano/commit/0d121a85168783d8e19d12fc422e3e476e753f13))
* exempt generated code, erased interfaces and attributes from MS0013 ([#247](https://github.com/danfma/metano/issues/247)) ([f652e76](https://github.com/danfma/metano/commit/f652e76406143b6d8b112983de931c06f016e4b4))
* extend the runtime smoke test to declaration specifiers ([#249](https://github.com/danfma/metano/issues/249)) ([9b95ac1](https://github.com/danfma/metano/commit/9b95ac15eedbc97828356606265973c25ebc9fde))
* gate branded value reads on primitive-backed wrappers ([#245](https://github.com/danfma/metano/issues/245)) ([3d47c7c](https://github.com/danfma/metano/commit/3d47c7cfd4918d0edb0f618ffe7718204adf70dc))
* harden exception lowering for chains, overrides and side effects ([#246](https://github.com/danfma/metano/issues/246)) ([7e4f8eb](https://github.com/danfma/metano/commit/7e4f8eb465708859d66aeb1e4161626b5dd18cbf))
* import cross-package types referenced only in expression bodies ([#286](https://github.com/danfma/metano/issues/286)) ([2339fff](https://github.com/danfma/metano/commit/2339fff56b94c15096960aeb93837d0b04ba9eae)), closes [#267](https://github.com/danfma/metano/issues/267)
* include reachable types in the generated SerializerContext ([#250](https://github.com/danfma/metano/issues/250)) ([a1f4e2c](https://github.com/danfma/metano/commit/a1f4e2c99c386652eeb83c7687879f3871d4f127)), closes [#268](https://github.com/danfma/metano/issues/268) [#270](https://github.com/danfma/metano/issues/270)
* invalidate the group cache when a dependency version changes ([#299](https://github.com/danfma/metano/issues/299)) ([990a9d0](https://github.com/danfma/metano/commit/990a9d099398a3a1163b477ae7e9446e3f1f0054))
* keep base message for Message overrides and treat cast nulls as absent ([#246](https://github.com/danfma/metano/issues/246)) ([442e33b](https://github.com/danfma/metano/commit/442e33b5c519142e51d4d91e8112bd5f98bc314c)), closes [#baseMessage](https://github.com/danfma/metano/issues/baseMessage)
* keep C# null for optional-chain results and nullable patterns ([#256](https://github.com/danfma/metano/issues/256)) ([cd14e75](https://github.com/danfma/metano/commit/cd14e754c286e3ad916c8af7b14a5816a475931e)), closes [#265](https://github.com/danfma/metano/issues/265)
* keep erased interfaces' bases and police emitting attributes in MS0013 ([#247](https://github.com/danfma/metano/issues/247)) ([73cd358](https://github.com/danfma/metano/commit/73cd358e65d20c4139b0a26f600d87bfb40f651c))
* keep JsTuple element reads optional through null-conditional access ([#248](https://github.com/danfma/metano/issues/248)) ([3859092](https://github.com/danfma/metano/commit/385909273fa242acb0d2c80c784453c2bc125896))
* keep Message overrides visible across exception ancestors ([#246](https://github.com/danfma/metano/issues/246)) ([f8b5ddb](https://github.com/danfma/metano/commit/f8b5ddbc0f1770325b9d66e683f32f37776bfc73)), closes [#baseMessage](https://github.com/danfma/metano/issues/baseMessage)
* keep package.json exports when the transpilation cache is fully reused ([#273](https://github.com/danfma/metano/issues/273)) ([be31b84](https://github.com/danfma/metano/commit/be31b84409c03a28fe5e61ca86d612c3b676db91))
* keep the null short-circuit through mapped continuation steps ([#248](https://github.com/danfma/metano/issues/248)) ([b76bb1b](https://github.com/danfma/metano/commit/b76bb1bc94c8ab5861b8449cb9261a9aca78ad56))
* keep the receiver binding when a bound receiver is read past the chain root ([#248](https://github.com/danfma/metano/issues/248)) ([1175a0d](https://github.com/danfma/metano/commit/1175a0d27cf52f1644e10359323451e2dfeecd78))
* lift nullable operators and map Nullable<T> members ([#287](https://github.com/danfma/metano/issues/287)) ([8373fb5](https://github.com/danfma/metano/commit/8373fb5268e41f45ce90d81023049a8bfcecd2a6))
* lower as casts through the type-pattern test ([#279](https://github.com/danfma/metano/issues/279)) ([ac5573f](https://github.com/danfma/metano/commit/ac5573fd6d5a5bd1f9756d3dde5c41235616abbd)), closes [#263](https://github.com/danfma/metano/issues/263) [#263](https://github.com/danfma/metano/issues/263)
* lower derived records and switch-expression patterns correctly ([#238](https://github.com/danfma/metano/issues/238)) ([e9a4cb9](https://github.com/danfma/metano/commit/e9a4cb9046abad8aec24f06a09c02d275510d139))
* lower every null-conditional step through the regular pipeline ([#248](https://github.com/danfma/metano/issues/248)) ([675263d](https://github.com/danfma/metano/commit/675263d7c3b2c8e8a31599a562513996e083edf7))
* lower explicit interface implementations instead of emitting invalid names ([#278](https://github.com/danfma/metano/issues/278)) ([d96909c](https://github.com/danfma/metano/commit/d96909ca06142689e788cf46908433be80ec7d28)), closes [#247](https://github.com/danfma/metano/issues/247)
* lower object and collection initializers instead of dropping them ([#254](https://github.com/danfma/metano/issues/254)) ([02b7779](https://github.com/danfma/metano/commit/02b7779e40ec893646bab9ad87e7b35019673fd3))
* lower out parameters to tuple returns and destructuring call sites ([#265](https://github.com/danfma/metano/issues/265)) ([bf735c9](https://github.com/danfma/metano/commit/bf735c998bc52a42e18bf94d3ebafb46a8a34862))
* lower switch-statement pattern labels and is-pattern designators ([#239](https://github.com/danfma/metano/issues/239)) ([9b7223c](https://github.com/danfma/metano/commit/9b7223cab37b4af7a313f6ab4e664a3b73b0bc86)), closes [#271](https://github.com/danfma/metano/issues/271)
* make metano-runtime importable from Node ESM ([#249](https://github.com/danfma/metano/issues/249)) ([d65b6f3](https://github.com/danfma/metano/commit/d65b6f35880982d74c6d88a71f1fcd3fd663f55c))
* make the runtime smoke test's directory-subpath check fail when it should ([#249](https://github.com/danfma/metano/issues/249)) ([5c58d6c](https://github.com/danfma/metano/commit/5c58d6cca9b1cfa313132e91dd4481723c2e7044))
* map BCL exception constructor arguments by parameter role ([#246](https://github.com/danfma/metano/issues/246)) ([b79424e](https://github.com/danfma/metano/commit/b79424edd29c2f256bfc7b1a2bd59f7e4d478c26))
* map dictionary Keys/Values views and interface dictionary counts ([#295](https://github.com/danfma/metano/issues/295)) ([0fa9f4c](https://github.com/danfma/metano/commit/0fa9f4c7e54ba5227e0b95f6bbcc4f4f7d227652)), closes [#266](https://github.com/danfma/metano/issues/266) [#292](https://github.com/danfma/metano/issues/292)
* map double and float static helpers and special values ([#260](https://github.com/danfma/metano/issues/260)) ([927e1b7](https://github.com/danfma/metano/commit/927e1b7c41d5f63ff803dc697006dfb1c2b1d01f)), closes [#271](https://github.com/danfma/metano/issues/271) [#172](https://github.com/danfma/metano/issues/172) [#255](https://github.com/danfma/metano/issues/255) [#259](https://github.com/danfma/metano/issues/259) [#272](https://github.com/danfma/metano/issues/272)
* map GetValueOrDefault, Math.Round overloads, and string.Join ([#266](https://github.com/danfma/metano/issues/266)) ([e255868](https://github.com/danfma/metano/commit/e25586822794251eb7fc8ce0be50010186481ebf))
* print TypeScript expressions with operator precedence ([#244](https://github.com/danfma/metano/issues/244)) ([6efe8e1](https://github.com/danfma/metano/commit/6efe8e133f82143c41e3091ab23b2e084ddbfa23))
* report exports key collisions at transform time and refine subpath root ([#267](https://github.com/danfma/metano/issues/267)) ([e64b034](https://github.com/danfma/metano/commit/e64b034bfdbf7a69a29dce8ec20135e130c009b4))
* restore cross-package dependencies when package.json is rebuilt from the cache ([#299](https://github.com/danfma/metano/issues/299)) ([408db63](https://github.com/danfma/metano/commit/408db633c2404e884cb12a75360aa49740020d8d))
* support index-from-end and ranges and stop crashing on unsupported expressions ([#263](https://github.com/danfma/metano/issues/263)) ([6538935](https://github.com/danfma/metano/commit/6538935177ae76447d3d493bbe9ee27ed9e85373))
* treat the exponent sign as part of a template number literal ([#272](https://github.com/danfma/metano/issues/272)) ([02209c6](https://github.com/danfma/metano/commit/02209c6b6c083e7422a22b1ddf84aa092e21fd66))
* truncate integer division and keep every for-loop clause ([#307](https://github.com/danfma/metano/issues/307)) ([e344668](https://github.com/danfma/metano/commit/e344668c5e72ff1de636c5e22af2dccc05c1fc9b)), closes [#286](https://github.com/danfma/metano/issues/286)

### ♻️ Refactor

* address review findings on nested-type emission ([#264](https://github.com/danfma/metano/issues/264)) ([3488c71](https://github.com/danfma/metano/commit/3488c71a00640feb4f4749959b2062d2254a7092))
* model null-conditional access on Roslyn's conditional access operation ([#248](https://github.com/danfma/metano/issues/248)) ([3c784d5](https://github.com/danfma/metano/commit/3c784d5ff174d4f0a317923db58565747b3c3540))
* reuse generic IR and evaluate-once binding for exception lowering ([#246](https://github.com/danfma/metano/issues/246)) ([18ff972](https://github.com/danfma/metano/commit/18ff972f96d324022ad11832e5cd66d9b1969d85)), closes [#baseMessage](https://github.com/danfma/metano/issues/baseMessage)
* route every evaluate-once lowering through one binding helper ([#248](https://github.com/danfma/metano/issues/248)) ([47ef676](https://github.com/danfma/metano/commit/47ef6768df8efc82be9d5c706a0e2aca490a38a6))
* split BCL call reshaping by family and type default(TValue) ([#266](https://github.com/danfma/metano/issues/266)) ([20bcf70](https://github.com/danfma/metano/commit/20bcf707477f7d4a186c14e34c9235780388e438))

### 📝 Documentation

* add spec and plan for Node ESM runtime imports ([#249](https://github.com/danfma/metano/issues/249)) ([d188214](https://github.com/danfma/metano/commit/d1882140b42fa954626cbd9d58b4c979c5a4150a))
* align the smoke-test contract with the implemented script ([#249](https://github.com/danfma/metano/issues/249)) ([3cc8407](https://github.com/danfma/metano/commit/3cc840795c510a9c495adc5f519d2775a17c71fd))
* amend MS0013 rule with base-list, attribute and generated-code exemptions ([#247](https://github.com/danfma/metano/issues/247)) ([c2936dc](https://github.com/danfma/metano/commit/c2936dcd129823f22eb251642b313baeae7ef1c7))
* refine MS0013 exemptions for per-target erasure and emitting attributes ([#247](https://github.com/danfma/metano/issues/247)) ([bfa2110](https://github.com/danfma/metano/commit/bfa21108fd687c2ca879c7781c3c7798171136e3))
* specify an opt-in exports subpath root for EmitPackage ([#267](https://github.com/danfma/metano/issues/267)) ([6d76a32](https://github.com/danfma/metano/commit/6d76a326a8ac79d00340172636c738bdabf0f053))

## 2.6.1

_2026-06-29_

### 🐛 Bug Fixes

* import symbols referenced only inside nested record variants ([02c224c](https://github.com/danfma/metano/commit/02c224cb400e11b89285a45fd667a098f16ccf0a))

## 2.6.0

_2026-06-25_

### ✨ Features

* emit full-namespace TypeScript layout with self-cleaning incremental builds ([dd125ef](https://github.com/danfma/metano/commit/dd125ef2ba383b5a749d6ede4485d68935504dda))

### 🐛 Bug Fixes

* harden orphan pruning against null manifest and directory-read failures ([6272918](https://github.com/danfma/metano/commit/6272918e8864c1ef54288af80027dfb9706cbbd1))
* prune stale package.json exports when the last transpilable type is removed ([78eaaf6](https://github.com/danfma/metano/commit/78eaaf67bb4570f0ddc1342cf2ab6391252a5cfc))

### 📝 Documentation

* mark sample-regeneration tasks complete in feature 005 tasks ([8411df2](https://github.com/danfma/metano/commit/8411df2ee40dde2567e4a98e8c8825279fe99c16))
* reconcile baseline matrix and cross-package docs with full-namespace layout ([5fe9c1c](https://github.com/danfma/metano/commit/5fe9c1ccfa5a86844c345067c0b028db59c8d9e1))

## 2.5.0

_2026-06-23_

### ✨ Features

* add configurable isolated subpath-import alias for generated packages ([a0856f2](https://github.com/danfma/metano/commit/a0856f26c4f806259f995d663bcf7815f0052cab))

## 2.4.0

_2026-06-03_

### ✨ Features

* add JS-interop primitives ([JsTuple], [JsCallable], tuple deconstruction) ([9dab074](https://github.com/danfma/metano/commit/9dab07464c3c37756d67d60024d1fed8e1d64828))
* add JSX/TSX code generation from C# components ([6e1279c](https://github.com/danfma/metano/commit/6e1279ce6431a3827d0664c5f42524400252b0f5))
* **build:** incremental skip + ItemGroup args for MetanoTranspile ([#230](https://github.com/danfma/metano/issues/230)) ([b531c94](https://github.com/danfma/metano/commit/b531c94a78edcc7c8746df6f5e262c1ab702084d))
* **compiler:** copy <MetanoAsset> static assets to generated output ([#199](https://github.com/danfma/metano/issues/199)) ([23078f6](https://github.com/danfma/metano/commit/23078f6866bb6a4c14d8f5dbbafdf3db5abd4174))

### 🐛 Bug Fixes

* **build:** consolidate Metano.Build targets + add MetanoEnabled opt-out ([#230](https://github.com/danfma/metano/issues/230)) ([618eede](https://github.com/danfma/metano/commit/618eede3b84eaa2f78f3cddb2fbf97df44d2f36e))
* **compiler:** address PR review findings on asset copy ([#199](https://github.com/danfma/metano/issues/199)) ([a0805cb](https://github.com/danfma/metano/commit/a0805cb308c032ae4095b12487937ebf5f8d4c51))
* correct JSX codegen lambda arity, text escaping, prop-rewrite coverage, and cross-package component imports ([d04ef79](https://github.com/danfma/metano/commit/d04ef79072749d17afaed3a9d5b69a85a3cd6d16)), closes [#002](https://github.com/danfma/metano/issues/002)
* handle IrLinqChain in JSX prop-reference rewrite and regenerate samples ([eb1cccc](https://github.com/danfma/metano/commit/eb1cccc2ec75f8c9b2bc2c23ff66e51bfaca54d3)), closes [#002](https://github.com/danfma/metano/issues/002)
* stop branded records from requesting an unused HashCode helper import ([e8692d2](https://github.com/danfma/metano/commit/e8692d284620065f216e864637f666655256821a))

### ♻️ Refactor

* **annotations:** hygiene sweep across Metano.Annotations ([#229](https://github.com/danfma/metano/issues/229)) ([54c82a1](https://github.com/danfma/metano/commit/54c82a11a8b3273d0087a5d7df28c084d06435e6))
* **compiler:** consolidate fold helpers + Dart duplication ([#225](https://github.com/danfma/metano/issues/225)) ([ced1abb](https://github.com/danfma/metano/commit/ced1abb0822c0e0abe424b81de7bd12969a11f44))
* **compiler:** dispatch JSON descriptor build on JsonPropertyKind enum ([#231](https://github.com/danfma/metano/issues/231)) ([f2efda6](https://github.com/danfma/metano/commit/f2efda6cedf2a0bdcc4e885973b93823d7ecb338))
* **compiler:** extract [Inline] cascade arm into thin rewriter ([#221](https://github.com/danfma/metano/issues/221)) ([5cfe60b](https://github.com/danfma/metano/commit/5cfe60b309096085f14c8586e94701acb38cd428))
* **compiler:** extract Emit/Import template lowering into rewriter ([#221](https://github.com/danfma/metano/issues/221)) ([b996868](https://github.com/danfma/metano/commit/b996868b122a6465ae09b9324a00510329c6eeaf))
* **compiler:** extract extension-method cascade arm into rewriter ([#221](https://github.com/danfma/metano/issues/221)) ([ae84f53](https://github.com/danfma/metano/commit/ae84f53cf815b98d1b3b426664ed665398c344d5))
* **compiler:** extract invocation cascade into rewriter chain ([#221](https://github.com/danfma/metano/issues/221)) ([460b9fb](https://github.com/danfma/metano/commit/460b9fbdaefcb7d4df780867f1821e6f982e505f))
* **compiler:** extract named helpers per naming convention ([e8bb9c2](https://github.com/danfma/metano/commit/e8bb9c2d50618ae91a0fe6d2fbe788470fda690e))
* **compiler:** extract TypeTransformer Parallel.For body ([#222](https://github.com/danfma/metano/issues/222)) ([ad20534](https://github.com/danfma/metano/commit/ad205346fc962d3ae6542aa3f5ffd1ff5ccb037c))
* **compiler:** hoist ImportCollector skip-list into a HashSet ([#224](https://github.com/danfma/metano/issues/224)) ([195dedf](https://github.com/danfma/metano/commit/195dedfc2462361ac9831639cdeaa8af59247c78))
* **compiler:** preserve concrete export kind in per-group cache ([#220](https://github.com/danfma/metano/issues/220)) ([fd29f23](https://github.com/danfma/metano/commit/fd29f23c6c8723396bb9c52c4d7dbbe6fc113f6f))
* **compiler:** split IrExpressionExtractor into themed partials ([#221](https://github.com/danfma/metano/issues/221)) ([22d691b](https://github.com/danfma/metano/commit/22d691b50a4b4053018fa2640083e35a1a5196fd))
* **compiler:** split IrToTsClassBridge into thematic partial files ([#223](https://github.com/danfma/metano/issues/223)) ([9c52ee8](https://github.com/danfma/metano/commit/9c52ee854554bfd03d9b5009c1b985fe1e77fe1f))
* **compiler:** split IrToTsClassEmitter.Transform into named phases ([#223](https://github.com/danfma/metano/issues/223)) ([4ff44fd](https://github.com/danfma/metano/commit/4ff44fd5265cb06dc40692697f64e2c54b5c5fc6))
* **compiler:** split TypeTransformer.BuildTypeStatements + drains ([#222](https://github.com/danfma/metano/issues/222)) ([5ef3b6f](https://github.com/danfma/metano/commit/5ef3b6fba5fbf427db010bacbd73c252e707dfc4))
* **compiler:** unify diagnostics sink discipline across TS + Dart ([#226](https://github.com/danfma/metano/issues/226)) ([15a9d52](https://github.com/danfma/metano/commit/15a9d52a13b2147814ef59e3d36c35b4020e5395)), closes [#218](https://github.com/danfma/metano/issues/218)
* migrate SolidJS signal binding onto JS-interop primitives ([6189a5e](https://github.com/danfma/metano/commit/6189a5e660b102d427c9f448bc72cbd76756dc37))

### 📝 Documentation

* **compiler:** refresh stale caching/annotation docstrings ([#232](https://github.com/danfma/metano/issues/232)) ([f0fc47b](https://github.com/danfma/metano/commit/f0fc47bb29a4b32334411cd21de7e11174b90b0f))
* ratify constitution and add baseline spec with multi-target evolution roadmap ([6af0d36](https://github.com/danfma/metano/commit/6af0d368e84b514bd38cbbd45fa77908ece0be4e))
* reconcile plan/tasks signal-lowering with shipped feature-003 primitives ([7bc2667](https://github.com/danfma/metano/commit/7bc266780d3d075d81f3f16b8b5416411ef547ac))
* retire old-spec after baseline parity sign-off ([2ed272f](https://github.com/danfma/metano/commit/2ed272f77b6affe6f90adadeb6cc8d2125a98fec))

## 2.3.0

_2026-05-12_

### ✨ Features

* **compiler:** --watch mode ([#18](https://github.com/danfma/metano/issues/18)) ([8fff5a7](https://github.com/danfma/metano/commit/8fff5a7e32db3acfd830f8148d114fb584fe02d9)), closes [#21](https://github.com/danfma/metano/issues/21) [#21](https://github.com/danfma/metano/issues/21) [#211](https://github.com/danfma/metano/issues/211) [#213](https://github.com/danfma/metano/issues/213) [#214](https://github.com/danfma/metano/issues/214)
* **compiler:** add [StrictUnionGuard] for shape-level union dispatch ([#154](https://github.com/danfma/metano/issues/154)) ([f09fc40](https://github.com/danfma/metano/commit/f09fc402723912a85982bfde08348850b1c925da)), closes [#88](https://github.com/danfma/metano/issues/88)
* **compiler:** broaden MS0024 trigger to non-LINQ [Queryable] callsites ([#218](https://github.com/danfma/metano/issues/218)) ([7c47a44](https://github.com/danfma/metano/commit/7c47a44ea474077bcec11af93d0abd1a89491770))
* **compiler:** emit qualified type refs in queryable expression trees ([eae3507](https://github.com/danfma/metano/commit/eae3507fffcfb2d66b48d319dc94c588544022b7)), closes [#203](https://github.com/danfma/metano/issues/203)
* **compiler:** extend queryable walker with new + nested lambda ([#206](https://github.com/danfma/metano/issues/206)) ([e633d2f](https://github.com/danfma/metano/commit/e633d2fe5b61f8b913390327bdb712b3e79daf34))
* **compiler:** fold static readonly + pure-arithmetic captures ([#208](https://github.com/danfma/metano/issues/208)) ([0a7d251](https://github.com/danfma/metano/commit/0a7d251ff60e06c0b915674b717757564743f0be))
* **compiler:** fuse adjacent LINQ stages at build time ([#207](https://github.com/danfma/metano/issues/207)) ([bf48474](https://github.com/danfma/metano/commit/bf484742bac5e70605c54a20d5be72c990b4361a))
* **compiler:** group closure hasher for PR 3b ([8b0c270](https://github.com/danfma/metano/commit/8b0c2703cbabdd7408e15b36f5f26acbab33704e))
* **compiler:** hoist pure repeated subtrees out of captured ExprTrees ([#209](https://github.com/danfma/metano/issues/209)) ([46ad6da](https://github.com/danfma/metano/commit/46ad6da689fe8a64762f97d15be4296a65276590))
* **compiler:** incremental cache MVP — whole-build short-circuit (ADR-0021) ([9eef85a](https://github.com/danfma/metano/commit/9eef85a3fa249b3f31b2c12d577d34525385c727)), closes [#21](https://github.com/danfma/metano/issues/21) [#18](https://github.com/danfma/metano/issues/18) [#18](https://github.com/danfma/metano/issues/18) [#21](https://github.com/danfma/metano/issues/21) [#211](https://github.com/danfma/metano/issues/211) [#213](https://github.com/danfma/metano/issues/213) [#18](https://github.com/danfma/metano/issues/18)
* **compiler:** lower extension indexers via item$get / item$set helpers ([#156](https://github.com/danfma/metano/issues/156)) ([7bfe7dd](https://github.com/danfma/metano/commit/7bfe7dd2a33b88a190b7786faad71a72be9b149f))
* **compiler:** lower extension property setters via $set helpers ([#156](https://github.com/danfma/metano/issues/156)) ([6768eb5](https://github.com/danfma/metano/commit/6768eb58e26bf613d8d9c101a4cd1a4f6adf8aaa))
* **compiler:** lower static extension members to module helpers ([#156](https://github.com/danfma/metano/issues/156)) ([457d2b5](https://github.com/danfma/metano/commit/457d2b537b1bfb93cb7791ec59c8016180007bb2))
* **compiler:** MS0024 hard error for explicit queryable opt-in ([#205](https://github.com/danfma/metano/issues/205)) ([95ca446](https://github.com/danfma/metano/commit/95ca446a7d2845fcf0e5cfb48d5fc2f8001aac07))
* **compiler:** parallelize TypeTransformer per file group (ADR-0020) ([b37c6d2](https://github.com/danfma/metano/commit/b37c6d2cae5336c7e6621fd3dabc0228dd91cfdb)), closes [#21](https://github.com/danfma/metano/issues/21) [#18](https://github.com/danfma/metano/issues/18) [#211](https://github.com/danfma/metano/issues/211) [#21](https://github.com/danfma/metano/issues/21) [#211](https://github.com/danfma/metano/issues/211) [#21](https://github.com/danfma/metano/issues/21) [#18](https://github.com/danfma/metano/issues/18)
* **compiler:** per-group skip integration (PR 3c) ([6dd58b6](https://github.com/danfma/metano/commit/6dd58b61788d5c9f377b01902a9ccb4c5486df83)), closes [#21](https://github.com/danfma/metano/issues/21) [#18](https://github.com/danfma/metano/issues/18) [#21](https://github.com/danfma/metano/issues/21) [#18](https://github.com/danfma/metano/issues/18) [#211](https://github.com/danfma/metano/issues/211) [#213](https://github.com/danfma/metano/issues/213) [#214](https://github.com/danfma/metano/issues/214) [#215](https://github.com/danfma/metano/issues/215) [#216](https://github.com/danfma/metano/issues/216)
* **compiler:** per-type signature hasher for PR 3b ([590a5c6](https://github.com/danfma/metano/commit/590a5c6f579e7badf9f875d35f5d734bae75cafc))
* **compiler:** type-level dependency graph backbone for [#18](https://github.com/danfma/metano/issues/18) + [#21](https://github.com/danfma/metano/issues/21) ([fcf999f](https://github.com/danfma/metano/commit/fcf999fc9fc6fe8098b1aa395451ee7172b0ee86))
* **runtime:** migrate array provider to getStages + document linq slot ([#200](https://github.com/danfma/metano/issues/200)) ([b5f0101](https://github.com/danfma/metano/commit/b5f0101f3e079a73d646d6d54ddfbc6113b62895))
* **runtime:** publish ExprTree visitor API for queryable providers ([f77fa13](https://github.com/danfma/metano/commit/f77fa1370fbfc6f45511e00dfa7b4c94c4284c53)), closes [#198](https://github.com/danfma/metano/issues/198)

### 🐛 Bug Fixes

* address PR [#204](https://github.com/danfma/metano/issues/204) review + add pre-push targets/ sync check ([6815397](https://github.com/danfma/metano/commit/681539750b60be6ee99d78b30e600f3e6bf6e8ed)), closes [C#-style](https://github.com/danfma/C/issues/-style)
* **compiler,runtime:** record equals() routes value-wrapper fields through valueEquals ([#202](https://github.com/danfma/metano/issues/202)) ([3fd0659](https://github.com/danfma/metano/commit/3fd0659275818ef2940f0a8913164b70c267404e))
* **compiler:** gate per-group cache writes on disk-touching runs ([9776c13](https://github.com/danfma/metano/commit/9776c13340dfb83253246d38cfd1cb8b72b35260)), closes [#217](https://github.com/danfma/metano/issues/217)
* **compiler:** harden per-group cache against config drift, tampering, and error runs ([669755f](https://github.com/danfma/metano/commit/669755fadb08be396895457eac2327dcd38d782b)), closes [#217](https://github.com/danfma/metano/issues/217)
* **compiler:** make parallel TypeTransformer's shared sinks actually thread-safe ([4147f83](https://github.com/danfma/metano/commit/4147f83275cacf0b5065893b3b60deca89b9dde2)), closes [#213](https://github.com/danfma/metano/issues/213)
* **compiler:** stabilise IrTypeSignatureHasher cache key (gemini review) ([e2a246c](https://github.com/danfma/metano/commit/e2a246cdedd08812d881388d4637b71311adb147)), closes [#216](https://github.com/danfma/metano/issues/216)
* **compiler:** tighten incremental cache key + harden cache reads ([47baaed](https://github.com/danfma/metano/commit/47baaed4b40b270f1838626d8d5656f9d096e420)), closes [#214](https://github.com/danfma/metano/issues/214)
* **compiler:** tighten WatchHost debounce + sync per Copilot review ([6e89b62](https://github.com/danfma/metano/commit/6e89b62dc0f8e9ff2d5939c3f0c03744ebffb1ec)), closes [#215](https://github.com/danfma/metano/issues/215)
* **compiler:** tighten WatchHost rename + error handling, unsubscribe Ctrl+C handler ([695002b](https://github.com/danfma/metano/commit/695002bd6422852cbb6c1b911f975355dfc53857)), closes [#215](https://github.com/danfma/metano/issues/215)
* **compiler:** verify WatchHost review findings already landed ([9212907](https://github.com/danfma/metano/commit/9212907fbc546da2570400d6f30908d97bc3a415))
* **dependency-graph:** address PR [#211](https://github.com/danfma/metano/issues/211) review findings ([4fce313](https://github.com/danfma/metano/commit/4fce313656af2406c06ab760e3c174df8a6ff99e))
* **reorg:** correct cref namespaces + harden pre-push gate against build races ([7b88091](https://github.com/danfma/metano/commit/7b8809110fc54f1cabe3ecb9fafb9b0cc74fec65))

### ♻️ Refactor

* **compiler:** route ExprTree member/method casing through target-aware policy ([#210](https://github.com/danfma/metano/issues/210)) ([21f9713](https://github.com/danfma/metano/commit/21f9713d13c5a7e4a297fee5ec70ca9906a55f83))
* **compiler:** split Metano.Compiler folders by concern (ADR-0019) ([a16aafb](https://github.com/danfma/metano/commit/a16aafbfff7f29f55b955810428f9f045b7836f5))
* **namespaces:** nest Metano.{Dart,TypeScript}.* under Metano.Compiler.* ([6276672](https://github.com/danfma/metano/commit/62766726fa477a903a452cfb49c7d88ee6d920b3))

### 📝 Documentation

* ADR-0023 — per-group skip foundation (PR 3b setup) ([ecb81db](https://github.com/danfma/metano/commit/ecb81dbcb239e129f32c8b1b48fee777192a663f))
* **dependency-graph:** scope statement to signature surface only ([ed921d5](https://github.com/danfma/metano/commit/ed921d56549e839adb58ee531b12ea232d884899))
* **plans:** seed reorganization brief ([208cb95](https://github.com/danfma/metano/commit/208cb951ddefa47c19267edcb43bbfe1f1a5bce2))
* **roadmap:** editorial charter so docs/roadmap stays focused ([abf809d](https://github.com/danfma/metano/commit/abf809d133be762f7e0500cb5867b2c0c5a46847))

## 2.2.0

_2026-05-07_

### ✨ Features

* **compiler,ts:** Phase A — lower LINQ chains to pipe form ([#20](https://github.com/danfma/metano/issues/20)) ([73cd8f5](https://github.com/danfma/metano/commit/73cd8f501ebbf9a6e889818bc553bc7c56d6253d)), closes [#31](https://github.com/danfma/metano/issues/31)
* **compiler,ts:** Phase B — capture lambda body as IR expression tree for IQueryable ([#31](https://github.com/danfma/metano/issues/31)) ([d18acf3](https://github.com/danfma/metano/commit/d18acf3f8313cb70836c7288bbb88e007a75ce09))
* **metano-runtime,annotations:** add ExprTree slot + [Queryable] attribute ([#20](https://github.com/danfma/metano/issues/20) → [#31](https://github.com/danfma/metano/issues/31) prep) ([15c0157](https://github.com/danfma/metano/commit/15c015783841d5c5e46bba01b1dd7f7522f4d444))
* **metano-runtime,compiler:** replace legacy LINQ with pipe runtime + groupBy + 32 overloads ([#20](https://github.com/danfma/metano/issues/20)) ([1462c04](https://github.com/danfma/metano/commit/1462c048630948fdcc095cf791c6c8c73575a17e))
* **metano-runtime:** linq-pipe operators wrap generator behind Symbol.iterator ([#20](https://github.com/danfma/metano/issues/20)) ([ed81252](https://github.com/danfma/metano/commit/ed81252c014e3fb1602b94124f2685a1e30f270e))
* **metano-runtime:** prototype pipe-based LINQ runtime ([#20](https://github.com/danfma/metano/issues/20)) ([92715a5](https://github.com/danfma/metano/commit/92715a5ec8acbaf4ad4c73ae9dd2e28bfb254b1c))
* **sample,runtime,compiler:** SQLite EF-lite provider via captured expression trees ([#198](https://github.com/danfma/metano/issues/198), [#200](https://github.com/danfma/metano/issues/200)) ([64ad51b](https://github.com/danfma/metano/commit/64ad51bd33cdec3f9efa26a897887bf0ea5e2b16))
* **sample:** demo IQueryable provider over arrays via Phase B trees ([#31](https://github.com/danfma/metano/issues/31)) ([59b3ebb](https://github.com/danfma/metano/commit/59b3ebbf638570656a587ca13c1ec25d28f0159c)), closes [#196](https://github.com/danfma/metano/issues/196)
* **sample:** log emitted SQL via optional logger callback ([86b1592](https://github.com/danfma/metano/commit/86b159220d8046801e2d3d72af42f9b0d93ffaf0))

### 🐛 Bug Fixes

* **compiler,sample:** address PR [#197](https://github.com/danfma/metano/issues/197) review findings ([d17b86d](https://github.com/danfma/metano/commit/d17b86d4527f63524b40b02ebad1f7669a513ecd))
* **compiler,ts:** address PR [#196](https://github.com/danfma/metano/issues/196) review findings ([3ae80a3](https://github.com/danfma/metano/commit/3ae80a3b5fdbbd79cbcf9985a15da53c3c964bd4))
* **metano-runtime,compiler:** address PR [#195](https://github.com/danfma/metano/issues/195) review findings ([6652f9f](https://github.com/danfma/metano/commit/6652f9fd8de530ebd1e2bd142089c097221255f9))
* **metano-runtime:** export Grouping and GroupByOp types from linq barrel ([4ed1ae5](https://github.com/danfma/metano/commit/4ed1ae5686c12e7282a59db6e74595a0fd50d53e))
* **sample,compiler:** address PR [#201](https://github.com/danfma/metano/issues/201) review findings ([a49efe8](https://github.com/danfma/metano/commit/a49efe8312c4dd04c92e63a98afeb637d00d2679))
* **sample:** biome compliance + main.ts entry for bun run . ([c0272bb](https://github.com/danfma/metano/commit/c0272bb6a992daf194f4cbbe18802bc8ed116b61)), closes [C#-emitted](https://github.com/danfma/C/issues/-emitted)

### ♻️ Refactor

* **metano-runtime:** linq-pipe operators return tagged descriptors ([#20](https://github.com/danfma/metano/issues/20)) ([47bbe7c](https://github.com/danfma/metano/commit/47bbe7c448511bef1edd5e2aaeed79a336546de2))
* **metano-runtime:** nest queryable meta + add ExprCapture ([#20](https://github.com/danfma/metano/issues/20) → [#31](https://github.com/danfma/metano/issues/31)) ([7e635eb](https://github.com/danfma/metano/commit/7e635ebf99095ef11471030ba66a0589202e560b)), closes [#5](https://github.com/danfma/metano/issues/5) [#6](https://github.com/danfma/metano/issues/6)

### 📝 Documentation

* **linq:** fix stale linq-pipe paths + expression field name in PR [#195](https://github.com/danfma/metano/issues/195) review ([f39ede1](https://github.com/danfma/metano/commit/f39ede10c73839a81f2ddde93664e195523152f1))

## 2.1.0

_2026-05-02_

### ✨ Features

* **cli:** add --dry-run flag ([#19](https://github.com/danfma/metano/issues/19)) ([d035bba](https://github.com/danfma/metano/commit/d035bba173076abb3c8b6fd26f5db80419542207))
* **ts:** support direct recursion in [Inline] methods via named function expression ([#194](https://github.com/danfma/metano/issues/194)) ([04f5813](https://github.com/danfma/metano/commit/04f5813c3ba1dcfd79e1978980399fcb69cab9c1))

### 🐛 Bug Fixes

* **compiler:** normalize args at [Emit] template call site ([#192](https://github.com/danfma/metano/issues/192)) ([221f54d](https://github.com/danfma/metano/commit/221f54dac25da209f79ccc61ac6277cce036e110))
* **compiler:** propagate [Name(target, ...)] through method/interface type references ([#170](https://github.com/danfma/metano/issues/170)) ([4cc97be](https://github.com/danfma/metano/commit/4cc97be9bd614843f3e0d78ee18529ec1a10afe4))
* **import-collector:** register [NoContainer] method-group references for import ([#179](https://github.com/danfma/metano/issues/179)) ([b88595e](https://github.com/danfma/metano/commit/b88595e81e3e2930fe6728329389a21b5417551c))
* **import-collector:** scan referenced assemblies for [NoContainer] exports ([#178](https://github.com/danfma/metano/issues/178)) ([f171da5](https://github.com/danfma/metano/commit/f171da59a9f40ff1ae5696df65fdccf5d6582ebf))
* **ts:** drop parameter-property modifiers on dispatcher overload sigs + rest impl ([#25](https://github.com/danfma/metano/issues/25)) ([d5e2f6d](https://github.com/danfma/metano/commit/d5e2f6dfbabca88324ac7fb86650123b854aa03b))
* **ts:** split record positional params into field + rest ctor parameter ([#152](https://github.com/danfma/metano/issues/152)) ([dbf3fc3](https://github.com/danfma/metano/commit/dbf3fc3bbc5ecb1c5b601e2a542102a09a5f74e4)), closes [#145](https://github.com/danfma/metano/issues/145)

### ♻️ Refactor

* **import-collector:** bundle walker buckets into ImportCollectionSink ([#192](https://github.com/danfma/metano/issues/192)) ([9a942d2](https://github.com/danfma/metano/commit/9a942d2dfc93bdcf5bab9a761439c6b2a6471fe7))

### 📝 Documentation

* **annotations:** pin [External] + [Import] resolution recipe ([#190](https://github.com/danfma/metano/issues/190)) ([285ceb2](https://github.com/danfma/metano/commit/285ceb25d955de47261909e89c6ed4dc65770bff))

## 2.0.0

_2026-05-01_

### ⚠ BREAKING CHANGES

* **annotations:** [NoEmit] and [NoTranspile] are removed. Replace any
[NoEmit] usage with [Ignore] (semantics carry over). Replace any
[NoTranspile] with [Ignore] when the type is .NET-only, or with [External]
when it is an ambient TypeScript shape that transpiled code legitimately
references. Member-level [NoTranspile] without a replacement should switch
to member-level [Ignore].

Compiler changes:

- ValidateIgnoreReferences now skips members marked [Ignore] (an [Ignore]
  helper that takes an [Ignore] marker stays silent).
- Member-level reference validation: invocations and member access on
  [Ignore] methods/properties/fields/events from transpilable code raise
  MS0013 with the member's owner.member name in the message.
- IrTypeRefMapper threads the active TargetLanguage through HasIgnore so a
  type ignored only for the active backend is correctly marked
  IsIgnored=true in the IR (and IsTranspilable=false), keeping downstream
  paths like lambda parameter lowering and runtime guard generation
  consistent with the per-target contract.
- IR field IrNamedTypeSemantics.IsNoEmit renamed to IsIgnored.
- DiagnosticCodes.NoEmitReferencedByTranspiledCode renamed to
  IgnoreReferencedByTranspiledCode (the MS0013 code itself is unchanged).

Tests:

- New IgnoreDotNetOnlyTests pin the MS0013 contract on every reference
  position (parameter, return, field type, body, generic argument,
  per-target gating).
- Former NoEmitTranspileTests renamed to ExternalAmbientTranspileTests; the
  ambient cases all reference [External] now, matching the new semantics.
- Test methods disambiguated (Ignore_ExcludesTypeFromAssemblyWideTranspile,
  Ignore_OverridesExplicitTranspileAttribute, IgnorePerTarget_*).

### ✨ Features

* **annotations:** collapse [NoEmit]/[NoTranspile]/[Ignore] into single [Ignore] ([06b5e43](https://github.com/danfma/metano/commit/06b5e438abe878819f5e5f0d85ba37a9c9d97f04))

### 🐛 Bug Fixes

* **ts:** align import-type form with Biome's expectation ([5714185](https://github.com/danfma/metano/commit/5714185cfc2bca810e2db72552ca2da322e40b08))

## 1.1.0

_2026-05-01_

### ✨ Features

* **compiler:** enhance type checking, import handling, and constructor extraction ([0ec6081](https://github.com/danfma/metano/commit/0ec60812ffbe5dfbe33dd95f78864cd6347651be))

## 1.0.3

_2026-04-30_

### 🐛 Bug Fixes

* **release:** use RELEASE_TAG instead of GITHUB_REF_NAME for npm publish ([13db217](https://github.com/danfma/metano/commit/13db2176009b9c4c115cd0a09f1eac8b3149db5b))

## 1.0.2

_2026-04-30_

### ♻️ Refactor

* **release:** drop dotnet-releaser, use dotnet pack + nuget push directly ([f6c98af](https://github.com/danfma/metano/commit/f6c98af567533b072d63ce5e1747c83a0b250f8f))

## 1.0.1

_2026-04-30_

### 🐛 Bug Fixes

* **release:** install npm deps before metano-runtime build in publish-on-tag ([feba5dc](https://github.com/danfma/metano/commit/feba5dc15fa2302d2e3c8a95783284706f6f27cb))
* **release:** split publish-on-tag into independent NuGet and npm jobs ([7b1a5d2](https://github.com/danfma/metano/commit/7b1a5d23c1468336dc6b45c67a9fd1e240e1d85b))

## 1.0.0

_2026-04-30_

### ✨ Features

* **compiler:** add --file-prefix CLI flag for opaque generated-file headers ([8c05ec1](https://github.com/danfma/metano/commit/8c05ec19d63ad0fb82ea4aae92686ce7357531ee))
* **ir:** materialize [Inline] method as lambda when passed as value ([129661d](https://github.com/danfma/metano/commit/129661de3ca3ece36eb43bce807be0369eb638a9)), closes [#193](https://github.com/danfma/metano/issues/193)

### ♻️ Refactor

* **annotations:** rename [Erasable] → [NoContainer] + add InlineMode ([358fb37](https://github.com/danfma/metano/commit/358fb37985ac827e49eba757b9efda618227f1ed))

### 📝 Documentation

* add ADR-0017 + update spec catalogs for [NoContainer] / InlineMode ([31859c6](https://github.com/danfma/metano/commit/31859c6d7acf7187f588b3d0918c7410992ca7ed))

## 0.9.0

### ✨ Features

- **Dart target prototype.** New `Metano.Compiler.Dart` project ships
  the shape-only Dart backend: `metano_runtime` Dart package with
  hashing/equality primitives, `MetanoObject` base injection,
  `DartImportCollector` wired to runtime requirements, declarative
  BCL mappings via target-aware `[MapMethod]` attributes, and Dart
  delegate lowering to typedefs.
- **`[ObjectArgs]` family.** Object-literal call shape now covers
  static methods, instance methods, and constructors via a `create`
  factory pattern (#163, #167). Type arguments survive the lowering
  (#169) and trailing `params` arguments fold into an array literal
  (#186).
- **`[Emit]` template `$T0` placeholder.** Generic type arguments
  splice into the lowered template verbatim — `Foo.Of<Bar>(...)`
  emits with `Bar` in the template body. Closes #189.
- **Method-level `[Import]` lowering.** A method annotated with
  `[Import(name, from)]` now lowers every call site to a direct
  invocation of the imported identifier and auto-emits the import
  line on the consumer file. The declaring class no longer emits a
  stub. Pairs with `[Emit]` for templated facades. Closes #188.
- **`[ImportAlias]` attribute.** File-scoped TS module carrier for
  picking the import binding name when the C# type's name collides
  (#184). Complements automatic alias synthesis when an erasable
  factory shadows a transpilable type (#183) and propagation of C#
  `using X = Y;` aliases through to TS imports (#182).
- **TypeScript class inheritance.** `extends` + `abstract` modifiers
  emit on the class surface (#118). Sealed hierarchies emit a union
  guard built around a shared discriminator (#88).
- **Extension helper lowering.** Transpilable extension members now
  lower to helper calls at the call site (#156); names propagate
  through `[Name]` and clashes between extension classes raise the
  new MS0021 diagnostic.
- **Function shape coverage.** Default parameter values emit on
  methods and functions (#115). Named arguments reorder into
  declaration order (#157). C# `params` map to TS rest parameters
  (#145). `[Transpile]` delegates emit named type aliases (#122).
- **Internal-visibility surface.** `internal` members now reach the
  TS class output instead of being silently dropped (#162).
- **`[Inline]` propagation.** A static class marked `[Inline]`
  propagates the marker to every member, removing the per-member
  bookkeeping (#107).
- **`[Erasable]` diagnostic — MS0020.** Two `[Erasable]` factories
  resolving to the same emitted name surface as a hard error
  pointing at both definitions.
- **`[NoEmit]` / `[External]` redefinition.** `[NoEmit]` becomes a
  pure .NET-only painting marker; `[External]` widens to cover every
  ambient binding shape that previously leaned on `[NoEmit]`. Class-
  level flatten dropped from `[External]` — flatten now requires
  `[Erasable]` opt-in (#106 PR1–5). MS0013 surfaces misuse.
- **DOM bindings library.** New `Metano.TypeScript.DOM` project
  exposes `Document`, `Window`, `HtmlElement`, etc. as `[External]`
  ambient classes; `Js.Document` / `Js.Window` provide `[Erasable]`
  globals shortcuts.
- **SampleCounterV3 + V4 + V5.** V3 reworked as a mini-MVU/Flutter
  DSL. V4 wires a Flutter-style widget facade through `[Erasable]`
  + `[ObjectArgs]`. V5 ships an Inferno virtual-DOM consumer end-to-
  end with a JSX-flavored widget DSL.

### 🐛 Bug Fixes

- C# 14 `extension(R r) { … }` members now emit once instead of twice
  (Roslyn surfaces them both lifted on the static class and inside
  a synthetic empty-name nested type).
- IR fixes: throw expressions lower to an IIFE with a throw statement
  (#160); `new T()` on a generic type parameter raises MS0019 (#161);
  primary-constructor parameter rewrites cover switch/argument/local-
  var positions (#158); override methods are segregated from sibling
  overload groups (#159); abstract method parameter initializers are
  dropped (#147); abstract modifier is suppressed on records (#144);
  default initializers are dropped when a constructor parameter
  default already covers the field (#164, #165).
- TS imports collected through function, tuple, and type-predicate
  types (#148).

### 🧰 Maintenance

- Sample regeneration is now part of CI: `dotnet build` followed by
  `bunx biome format --write targets/` produces the canonical sample
  output and the drift check diffs against it.
- `Metano-packages.slnx` shipped as a solution alias scoped to the
  publishable projects so the release pipeline avoids file-lock
  conflicts with sample `AfterBuild` targets.

## 0.8.1

### 🐛 Bug Fixes

- `package.json` writes are now additive: hand-curated `type`,
  `sideEffects`, `name`, `imports`, and `exports` survive every
  regeneration. The transpiler only seeds missing fields and refreshes
  its own `{types, import}` exports, leaving user-added subpaths and
  augmented conditional fields untouched (#136).
- `metano-runtime` now declares `"sideEffects": false` so consumers'
  bundlers can tree-shake unused helpers. Verified bundle drop from
  175.1 KB to 1.96 KB on a `HashCode`-only entry — 88× smaller (#137).

### 🧰 Maintenance

- `dotnet-releaser.toml` adds Conventional Commits autolabelers so
  `feat:` / `fix:` / `chore:` etc. land in the right release-note
  sections instead of bundling under "🧰 Misc" (#135).
- Release workflow grants `pull-requests: write` and `issues: write`
  so dotnet-releaser can read merged-PR data when assembling the
  changelog.
- Pinned `dotnet-releaser` 0.16.0 → 0.18.1 for the Tomlyn config
  deserialization fix.
- Switched to a static `CHANGELOG.md` driving release notes —
  works around the GitHub `/commits/{sha}/pulls` 5xx flakiness that
  blocked the v0.8.1 changelog auto-generation.

## 0.8.0

See [the v0.8.0 release notes](https://github.com/danfma/metano/releases/tag/v0.8.0)
for the prior changeset.
