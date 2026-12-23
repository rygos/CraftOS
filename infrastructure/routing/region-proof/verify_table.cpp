// Test-only diagnostic, compiled against the already-pinned RapidJSON headers.
// The executable and synthetic maps are never copied into the runtime image.
#include <rapidjson/document.h>

#include <cmath>
#include <iomanip>
#include <iostream>
#include <optional>
#include <set>
#include <sstream>
#include <string>
#include <string_view>

namespace
{
using Value = rapidjson::Value;
using Result = std::optional<std::string>;
constexpr std::size_t MaxResponse = 4096;
constexpr double CoordTolerance = 0.000001;
constexpr double SnapToleranceMetres = 1.0;

enum class Mode { Connected, Disconnected, Missing };

struct Point
{
    double lon, lat;
    std::string_view name;
};
constexpr Point A{0.001, 0.002, "QA approach A"};
constexpr Point B{0.019, 0.002, "QA approach B"};
constexpr Point Island{0.010, 0.001, "QA island"};

const Value *field(const Value &object, const char *name)
{
    if (!object.IsObject())
        return nullptr;
    auto member = object.FindMember(name);
    return member == object.MemberEnd() ? nullptr : &member->value;
}

bool text(const Value *value, std::string_view expected)
{
    return value && value->IsString() &&
           std::string_view(value->GetString(), value->GetStringLength()) == expected;
}

bool unique(const Value &value, unsigned depth = 0)
{
    if (depth > 8)
        return false;
    if (value.IsObject())
    {
        std::set<std::string_view> names;
        for (auto member = value.MemberBegin(); member != value.MemberEnd(); ++member)
            if (!names.emplace(member->name.GetString(), member->name.GetStringLength()).second ||
                !unique(member->value, depth + 1))
                return false;
    }
    else if (value.IsArray())
    {
        for (const auto &item : value.GetArray())
            if (!unique(item, depth + 1))
                return false;
    }
    return true;
}

bool number(const Value *value)
{
    return value && value->IsNumber() && std::isfinite(value->GetDouble());
}

bool array2(const Value *value)
{
    return value && value->IsArray() && value->Size() == 2;
}

bool waypoint(const Value &value, const Point &expected)
{
    auto location = field(value, "location");
    auto distance = field(value, "distance");
    if (!array2(location) || !number(&(*location)[0]) || !number(&(*location)[1]) ||
        !number(distance) || distance->GetDouble() < 0 ||
        distance->GetDouble() > SnapToleranceMetres ||
        !text(field(value, "name"), expected.name))
        return false;
    return std::abs((*location)[0].GetDouble() - expected.lon) <= CoordTolerance &&
           std::abs((*location)[1].GetDouble() - expected.lat) <= CoordTolerance;
}

bool waypoints(const Value *value, const Point &first, const Point &second)
{
    return array2(value) && waypoint((*value)[0], first) && waypoint((*value)[1], second);
}

bool zero(const Value &value)
{
    return number(&value) && value.GetDouble() == 0;
}

bool duration(const Value &value)
{
    if (!number(&value))
        return false;
    double seconds = value.GetDouble();
    return seconds > 0 && seconds < 86400 &&
           std::abs(seconds * 10 - std::round(seconds * 10)) < 0.000001;
}

Result evaluate(Mode mode, std::string_view response)
{
    if (response.empty() || response.size() >= MaxResponse)
        return std::nullopt;
    auto line_end = response.find("\r\n");
    auto body_start = response.find("\r\n\r\n");
    if (line_end == std::string_view::npos || body_start == std::string_view::npos)
        return std::nullopt;
    auto status = response.substr(0, line_end);
    auto body = response.substr(body_start + 4);
    if (body.find('\0') != std::string_view::npos)
        return std::nullopt;
    rapidjson::Document json;
    json.Parse<rapidjson::kParseValidateEncodingFlag | rapidjson::kParseIterativeFlag>(body.data(), body.size());
    if (json.HasParseError() || !json.IsObject() || !unique(json) ||
        field(json, "fallback_speed_cells"))
        return std::nullopt;

    if (mode == Mode::Missing)
    {
        if ((status == "HTTP/1.1 400 Bad Request" || status == "HTTP/1.0 400 Bad Request") &&
            text(field(json, "code"), "NoSegment") && !field(json, "durations"))
            return "NoSegment";
        return std::nullopt;
    }

    // A NoTable error has no waypoints, so it cannot certify that this
    // disconnection test actually snapped both intended separate components.
    if ((status != "HTTP/1.1 200 OK" && status != "HTTP/1.0 200 OK") ||
        !text(field(json, "code"), "Ok"))
        return std::nullopt;
    const auto &second = mode == Mode::Connected ? B : Island;
    if (!waypoints(field(json, "sources"), A, second) ||
        !waypoints(field(json, "destinations"), A, second))
        return std::nullopt;
    auto matrix = field(json, "durations");
    if (!array2(matrix) || !array2(&(*matrix)[0]) || !array2(&(*matrix)[1]) ||
        !zero((*matrix)[0][0]) || !zero((*matrix)[1][1]))
        return std::nullopt;
    const auto &forward = (*matrix)[0][1];
    const auto &reverse = (*matrix)[1][0];
    if (mode == Mode::Disconnected)
        return forward.IsNull() && reverse.IsNull() ? Result("null") : std::nullopt;
    if (!duration(forward) || !duration(reverse))
        return std::nullopt;
    std::ostringstream result;
    result << std::fixed << std::setprecision(1) << forward.GetDouble() << ' ' << reverse.GetDouble();
    return result.str();
}

std::string response(std::string_view status, const std::string &body)
{
    return std::string("HTTP/1.1 ") + std::string(status) + "\r\nContent-Type: application/json\r\n\r\n" + body;
}

bool self_test()
{
    const std::string a = R"({"name":"QA approach A","location":[0.001,0.002],"distance":0})";
    const std::string b = R"({"name":"QA approach B","location":[0.019,0.002],"distance":0})";
    const std::string island = R"({"name":"QA island","location":[0.010,0.001],"distance":0})";
    auto table = [&](const std::string &second_source, const std::string &second_destination,
                     const std::string &matrix, const std::string &extra = "")
    {
        return response("200 OK", "{\"code\":\"Ok\",\"sources\":[" + a + "," + second_source +
                        "],\"destinations\":[" + a + "," + second_destination +
                        "],\"durations\":" + matrix + extra + "}");
    };
    const auto connected = table(b, b, "[[0,12.3],[45.6,0.0]]");
    const auto disconnected = table(island, island, "[[0,null],[null,0]]");
    return evaluate(Mode::Connected, connected) == Result("12.3 45.6") &&
           evaluate(Mode::Disconnected, disconnected) == Result("null") &&
           !evaluate(Mode::Disconnected, table(island, island, "[[0,12.3],[45.6,0]]")) &&
           !evaluate(Mode::Disconnected, table(island, island, "[[0,12.3],[null,0]]")) &&
           !evaluate(Mode::Disconnected, table(island, b, "[[0,null],[null,0]]")) &&
           !evaluate(Mode::Disconnected, table(b, island, "[[0,null],[null,0]]")) &&
           !evaluate(Mode::Disconnected,
                    table(R"({"name":"QA island","location":[0.010,0.002],"distance":0})",
                          island, "[[0,null],[null,0]]")) &&
           !evaluate(Mode::Disconnected,
                    table(R"({"name":"QA island","location":[0.010,0.001],"distance":2})",
                          island, "[[0,null],[null,0]]")) &&
           !evaluate(Mode::Disconnected, table(island, island, "[[0,null],[null,0]]",
                                                ",\"fallback_speed_cells\":[]")) &&
           !evaluate(Mode::Disconnected,
                    table(island, island, "[[0,null],[null,0]]", ",\"durations\":[[0,1],[1,0]]")) &&
           !evaluate(Mode::Connected, table(b, b, "[[0,0],[45.6,0]]")) &&
           !evaluate(Mode::Connected, table(b, b, "[[0,1.001],[45.6,0]]")) &&
           !evaluate(Mode::Disconnected, response("400 Bad Request", R"({"code":"NoTable"})")) &&
           evaluate(Mode::Missing, response("400 Bad Request", R"({"code":"NoSegment"})")) ==
               Result("NoSegment") &&
           !evaluate(Mode::Missing, response("400 Bad Request",
                                             R"({"code":"NoSegment","durations":[[0]]})")) &&
           !evaluate(Mode::Connected, connected + std::string(MaxResponse, 'x')) &&
           !evaluate(Mode::Connected, connected + "{") &&
           !evaluate(Mode::Connected, connected + std::string("\0x", 2));
}
} // namespace

int main(int argc, char **argv)
{
    if (argc != 2)
        return 2;
    std::string_view mode = argv[1];
    if (mode == "self-test")
    {
        if (!self_test())
            return 1;
        std::cout << "ok - strict synthetic table and waypoint parser self-tests\n";
        return 0;
    }
    Mode selected;
    if (mode == "connected")
        selected = Mode::Connected;
    else if (mode == "disconnected")
        selected = Mode::Disconnected;
    else if (mode == "missing")
        selected = Mode::Missing;
    else
        return 2;
    char data[MaxResponse];
    std::cin.read(data, sizeof data);
    auto result = evaluate(selected, std::string_view(data, static_cast<std::size_t>(std::cin.gcount())));
    if (!result)
    {
        // Never print response bodies, even for this synthetic test.
        std::cerr << "regional response rejected: " << mode << '\n';
        return 1;
    }
    std::cout << *result << '\n';
}
