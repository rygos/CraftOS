// Source preflight only. No large allocations or adversarial data.
#if !defined(__linux__) || !defined(__x86_64__) || defined(__ILP32__)
#error This backport is only assessed on Linux/amd64 LP64
#endif
#include <rapidjson/schema.h>
#include <rapidjson/stringbuffer.h>
#include <rapidjson/writer.h>
#include <cstdint>
#include <limits>
#include <string_view>
#include <type_traits>

#ifdef RAPIDJSON_NO_SIZETYPEDEFINE
#error Do not override the reviewed RapidJSON SizeType
#endif

using namespace rapidjson;
static_assert(sizeof(void*) == 8 && sizeof(size_t) == 8 && sizeof(long) == 8);
static_assert(std::is_same_v<SizeType, unsigned> && std::numeric_limits<SizeType>::digits == 32);
constexpr auto count = std::numeric_limits<SizeType>::max();
// Both expressions now widen before multiplication. Bound the corresponding
// counts in bytes for the default UTF-8 schema and object hash stack.
static_assert(sizeof(SchemaDocument::Ch) == 1);
static_assert(1 + static_cast<size_t>(count) * 2 == UINT64_C(8589934591));
static_assert(static_cast<size_t>(count) * 2 * sizeof(uint64_t) == UINT64_C(68719476720));
static_assert(std::numeric_limits<ptrdiff_t>::max() >= UINT64_C(68719476720));

int main()
{
    Document definition, data;
    definition.Parse(R"({"type":"array","uniqueItems":true,"items":{"type":"object","properties":{"a/b~c":{"type":"integer"}}}})");
    if (definition.HasParseError())
        return 1;
    SchemaDocument schema(definition);
    SchemaValidator validator(schema);
    constexpr auto sample = R"([{"a/b~c":2},{"a/b~c":3}])";
    data.Parse(sample);
    if (data.HasParseError() || !data.Accept(validator) || !validator.IsValid())
        return 2;
    StringBuffer encoded;
    Writer<StringBuffer> writer(encoded);
    if (!data.Accept(writer) || !writer.IsComplete() || std::string_view(encoded.GetString()) != sample)
        return 3;
    validator.Reset();
    data.Parse(R"([{"a/b~c":"other"}])");
    if (data.HasParseError() || data.Accept(validator) || validator.IsValid())
        return 4;
    StringBuffer pointer;
    if (!validator.GetInvalidDocumentPointer().Stringify(pointer) ||
        std::string_view(pointer.GetString()) != "/0/a~1b~0c")
        return 5;
    validator.Reset();
    data.Parse(R"([{"a/b~c":2},{"a/b~c":2}])");
    return data.HasParseError() || data.Accept(validator) || validator.IsValid() ? 6 : 0;
}
