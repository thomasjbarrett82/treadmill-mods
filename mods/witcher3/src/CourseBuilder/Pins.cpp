#include "Pins.h"

#include "Core/Ground.h"

namespace WitcherRun
{
    namespace
    {
        /// The game's own way of writing an object: a zero, then its fields with their names, types and sizes, then a zero.
        class Fields
        {
        public:
            explicit Fields(const Bytes& file) : file(file)
            {
                size_t strings = Number(0x28), names = Number(0x34), count = Number(0x38);
                for (size_t i = 0; i < count && i < 65536 && good; i++) list.push_back(Word(strings + Number(names + i * 8)));
            }

            /// Where the first object of the file is, and its end.
            std::pair<size_t, size_t> Object()
            {
                size_t entry = Number(0x58), size = Number(entry + 8), at = Number(entry + 12);
                return { at, std::min(at + size, file.size()) };
            }

            /// Calls with the name, the type, and where the value begins and ends. Returns where the object ends.
            template <class T> size_t Each(size_t at, size_t end, T&& call)
            {
                at++;
                while (at + 2 <= end && good)
                {
                    size_t name = Short(at);
                    if (name == 0) return at + 2;
                    size_t type = Short(at + 2), next = at + 4 + Number(at + 4);
                    if (next < at + 8 || next > end || name >= list.size() || type >= list.size()) { good = false; break; }
                    call(list[name], list[type], at + 8, next);
                    at = next;
                }
                good = false; // it has no end
                return end;
            }

            std::string Name(size_t at)
            {
                size_t name = Short(at);
                return name < list.size() ? list[name] : "";
            }
            float Float(size_t at) { return Take<float>(at); }
            std::uint32_t Number(size_t at) { return Take<std::uint32_t>(at); }
            bool good = true;

        private:
            template <class T> T Take(size_t at)
            {
                Reader r{ file, std::min(at, file.size()) };
                T value = r.Take<T>();
                good &= r.good;
                return value;
            }
            std::uint16_t Short(size_t at) { return Take<std::uint16_t>(at); }
            std::string Word(size_t at)
            {
                size_t end = at;
                while (end < file.size() && file[end] && end - at < 256) end++;
                if (end >= file.size()) { good = false; return ""; }
                return std::string(file.begin() + std::ptrdiff_t(at), file.begin() + std::ptrdiff_t(end));
            }

            const Bytes& file;
            std::vector<std::string> list;
        };
    }

    std::vector<Pin> Pin::Read(const Bytes& file)
    {
        if (file.size() < 0xA0 || std::memcmp(file.data(), "CR2W", 4) != 0) return {};
        Fields fields(file);
        auto vector = [&](size_t from, size_t to) {
            Vec3 at;
            fields.Each(from, to, [&](const std::string& name, const std::string&, size_t value, size_t) {
                if (name == "X") at.x = fields.Float(value);
                if (name == "Y") at.y = fields.Float(value);
                if (name == "Z") at.z = fields.Float(value);
            });
            return at;
        };
        std::vector<Pin> pins;
        auto [object, objectEnd] = fields.Object();
        fields.Each(object, objectEnd, [&](const std::string& name, const std::string&, size_t value, size_t end) {
            if (name != "mappinsInfo") return;
            size_t at = value + 4;
            for (auto left = fields.Number(value); left > 0 && fields.good; left--)
            {
                Pin pin;
                Vec3 arrive;
                at = fields.Each(at, end, [&](const std::string& field, const std::string&, size_t from, size_t to) {
                    if (field == "entityName") pin.tag = fields.Name(from);
                    if (field == "entityType") pin.type = fields.Name(from);
                    if (field == "entityPosition") pin.at = vector(from, to);
                    if (field == "fastTravelTeleportWayPointPosition") arrive = vector(from, to);
                    if (field == "fastTravelTeleportWayPointRotation")
                        fields.Each(from, to, [&](const std::string& angle, const std::string&, size_t v, size_t) { if (angle == "Yaw") pin.heading = -fields.Float(v); });
                });
                if (arrive.x != 0 || arrive.y != 0) pin.at = arrive;
                else pin.heading = 0;
                if (std::isfinite(pin.at.x) && std::isfinite(pin.at.y) && std::isfinite(pin.at.z) && fields.good) pins.push_back(std::move(pin));
            }
        });
        return fields.good ? pins : std::vector<Pin>{};
    }

    std::vector<Place> Pin::Places(const std::filesystem::path& game, const std::string& world, const GameText& texts)
    {
        auto bundles = game / "content" / "content0" / "bundles";
        std::vector<Place> places;
        for (auto [bundle, folder] : { std::pair("startup.bundle", "game\\hub_pins\\"), { "ep1.bundle", "dlc\\ep1\\data\\game\\hub_pins\\" }, { "bob.bundle", "dlc\\bob\\data\\game\\hub_pins\\" } })
        {
            auto name = folder + world + ".w2em";
            for (auto& pin : Read(Bundle(bundles / bundle, name).Read(name)))
            {
                if (pin.type != "RoadSign" && pin.type != "Harbor") continue;
                auto text = texts.Find("map_location_" + pin.tag);
                if (!text) text = pin.tag, std::ranges::replace(*text, '_', ' ');
                places.push_back({ *text, pin.at, pin.heading });
            }
        }
        std::ranges::sort(places, {}, [](const Place& p) { return Text::Lower(p.name); });
        return places;
    }
}
