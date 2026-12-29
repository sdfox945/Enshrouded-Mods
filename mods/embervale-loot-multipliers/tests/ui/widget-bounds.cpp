// SPDX-License-Identifier: MIT
// Isolated Dear ImGui geometry for the native primitives used by the ELM editor.
// Takes the upstream render harness headers on the compile include path.
#include "imgui.h"
#include "png.h"
#include "raster.h"

#include <algorithm>
#include <cmath>
#include <cstdio>
#include <string>

namespace {
int failures = 0;
int checked = 0;
constexpr float inset = 6;

void verify(bool condition, const char* description) {
    ++checked;
    if (!condition) {
        ++failures;
        std::fprintf(stderr, "FAIL: %s\n", description);
    }
}

float text_width(const char* label) {
    return ImGui::CalcTextSize(label, nullptr, true).x;
}

void inside(float left, float right, float top, float bottom, const char* description) {
    const ImVec2 min = ImGui::GetItemRectMin(), max = ImGui::GetItemRectMax();
    verify(min.x >= left - .25f && max.x <= right + .25f && min.y >= top - .25f && max.y <= bottom + .25f, description);
}

float button_width(const char* label) {
    return std::ceil(text_width(label) + 2 * ImGui::GetStyle().FramePadding.x + 2);
}

void actions(float width, const char* const* labels, int count) {
    const ImVec2 origin = ImGui::GetCursorScreenPos();
    const float height = std::ceil(ImGui::GetFontSize() + 2 * ImGui::GetStyle().FramePadding.y);
    const float gap = ImGui::GetStyle().ItemSpacing.x;
    float used = 0;
    for (int i = 0; i < count; ++i)
        used += button_width(labels[i]) + (i == 0 ? 0 : gap);
    float x = origin.x + std::max(0.0f, width - used), y = origin.y;
    for (int i = 0; i < count; ++i) {
        float w = button_width(labels[i]);
        if (x > origin.x && x + w > origin.x + width + .1f) {
            x = origin.x;
            y += height + gap;
        }
        ImGui::SetCursorScreenPos(ImVec2(x, y));
        ImGui::Button(labels[i], ImVec2(w, height));
        inside(origin.x, origin.x + width + .25f, y, y + height, "complete action hit rectangle");
        verify(w >= text_width(labels[i]) + 2 * ImGui::GetStyle().FramePadding.x, "action label and padding fit");
        x += w + gap;
    }
}

void fields(float width, bool disabled, bool narrow) {
    static const char* quantity[] = {"1\xc3\x97", "5\xc3\x97", "10\xc3\x97"};
    const ImVec2 start = ImGui::GetCursorScreenPos();
    const float height = std::ceil(ImGui::GetFontSize() + 2 * ImGui::GetStyle().FramePadding.y);
    const float gap = ImGui::GetStyle().ItemSpacing.x;
    const float button = std::max(height, std::max(button_width("+"), button_width("-")));
    const float arrow = ImGui::GetFrameHeight();
    const float combo = std::ceil(text_width(quantity[2]) + arrow + 2 * ImGui::GetStyle().FramePadding.x + 4);
    const float natural = button + gap + combo + gap + button;
    const bool show_steppers = natural + inset <= width && !narrow;
    float x = start.x;
    if (show_steppers) {
        ImGui::BeginDisabled(disabled);
        ImGui::Button("-##decrement", ImVec2(button, height));
        ImGui::EndDisabled();
        inside(start.x, start.x + width - inset, start.y, start.y + height, "decrement rectangle and its disabled size");
        x += button + gap;
    }
    ImGui::SetCursorScreenPos(ImVec2(x, start.y));
    ImGui::SetNextItemWidth(std::min(combo, width - inset));
    int selected = disabled ? 0 : 2;
    ImGui::Combo("##multiplier", &selected, quantity, 3);
    inside(start.x, start.x + width - inset, start.y, start.y + height, "combo rectangle matches row height");
    verify(ImGui::GetItemRectSize().x >= text_width(quantity[2]) + arrow + ImGui::GetStyle().FramePadding.x,
        "dropdown value and arrow fit, including 10x");
    if (show_steppers) {
        ImGui::SetCursorScreenPos(ImVec2(x + combo + gap, start.y));
        ImGui::BeginDisabled(!disabled);
        ImGui::Button("+##increment", ImVec2(button, height));
        ImGui::EndDisabled();
        inside(start.x, start.x + width - inset, start.y, start.y + height, "increment rectangle and its disabled size");
    }

    const float top = start.y + height + gap + 2;
    ImGui::SetCursorScreenPos(ImVec2(start.x, top));
    const float mark = text_width("%") + gap;
    float slider = std::min(width - mark - inset, text_width("200%") + 2 * height);
    ImGui::SetNextItemWidth(slider);
    int number = 200;
    ImGui::SliderInt("##percent", &number, 0, 200);
    inside(start.x, start.x + width - mark - inset + .25f, top, top + height, "percent slider hit rectangle");
    ImGui::SameLine(0, gap);
    ImGui::TextUnformatted("%");
    inside(start.x, start.x + width - inset + .25f, top, top + height + 1, "percentage unit remains visible");
    verify(slider > text_width("200") + 2 * ImGui::GetStyle().FramePadding.x, "full numeric percent text fits");
}

void banner_layers(float scale) {
    constexpr auto background = IM_COL32(29, 35, 53, 255);
    constexpr auto landscape = IM_COL32(203, 168, 91, 255);
    auto& io = ImGui::GetIO();
    io.DisplaySize = ImVec2(500, 320);
    ImGui::NewFrame();
    ImGui::SetNextWindowPos(ImVec2(0, 0));
    ImGui::SetNextWindowSize(io.DisplaySize);
    ImGui::Begin("Banner layering", nullptr, ImGuiWindowFlags_NoTitleBar | ImGuiWindowFlags_NoScrollbar);
    ImGui::PushFont(nullptr, 20 * scale);
    for (int variant = 0; variant < 3; variant++) {
        // The first case reproduces the old overload. The other two cover art present and absent.
        ImVec2 at(20, float(15 + variant * 88));
        ImVec2 end(at.x + 300 * scale, at.y + 68 * scale);
        ImDrawList* window = ImGui::GetWindowDrawList();
        (variant == 0 ? ImGui::GetForegroundDrawList() : window)->AddRectFilled(at, end, background);
        if (variant != 2)
            window->AddRectFilled(ImVec2(at.x + 185 * scale, at.y + 4), ImVec2(end.x - 4, end.y - 4), landscape);
        ImGui::SetCursorScreenPos(ImVec2(at.x + 9, at.y + 8));
        ImGui::TextUnformatted("Saved settings");
        ImGui::TextUnformatted("Custom profile");
    }
    ImGui::PopFont();
    ImGui::End();
    ImGui::Render();
    auto* frame = ImGui::GetDrawData();
    harness::update_textures(frame);
    harness::Picture pic;
    pic.resize(500, 320);
    harness::rasterise(pic, frame);
    for (int variant = 0; variant < 3; variant++) {
        const int y0 = 15 + variant * 88;
        int bright = 0;
        for (int y = y0 + 5; y < y0 + int(64 * scale); y++)
            for (int x = 26; x < 20 + int(179 * scale); x++) {
                auto* pixel = pic.at(x, y);
                if (pixel[0] > 170 && pixel[1] > 170 && pixel[2] > 170) bright++;
            }
        auto* art = pic.at(20 + int(240 * scale), y0 + int(33 * scale));
        verify((bright > 0) == (variant != 0), "banner captions visible with or without the landscape");
        verify((art[0] == 203) == (variant == 1), "only the corrected, populated banner shows art");
    }
}

void colors(ImGuiStyle& style) {
    const auto rgb = [](int r, int g, int b) { return ImVec4(r / 255.f, g / 255.f, b / 255.f, 1); };
    style.Colors[ImGuiCol_Text] = rgb(242, 237, 221);
    style.Colors[ImGuiCol_TextDisabled] = rgb(158, 169, 193);
    style.Colors[ImGuiCol_WindowBg] = rgb(29, 35, 53);
    style.Colors[ImGuiCol_FrameBg] = rgb(50, 56, 77);
    style.Colors[ImGuiCol_Button] = rgb(48, 53, 72);
    style.Colors[ImGuiCol_ButtonHovered] = rgb(69, 68, 80);
    style.Colors[ImGuiCol_Border] = rgb(99, 102, 125);
    style.Colors[ImGuiCol_SliderGrab] = rgb(235, 202, 142);
    style.FrameBorderSize = 1;
    style.FrameRounding = 3;
}

void frame(float fontSize, float unit, bool render, const std::string& output) {
    auto& io = ImGui::GetIO();
    io.DisplaySize = ImVec2(930, 480);
    auto& style = ImGui::GetStyle();
    style.FramePadding = ImVec2(std::round(8 * unit), std::max(2.f, std::round(4 * unit)));
    style.ItemSpacing = ImVec2(std::max(4.f, std::round(7 * unit)), std::max(4.f, std::round(7 * unit)));
    ImGui::NewFrame();
    ImGui::PushFont(nullptr, fontSize);
    ImGui::SetNextWindowPos(ImVec2(32, 35));
    ImGui::SetNextWindowSize(ImVec2(866, 405));
    ImGui::Begin("Specimen", nullptr, ImGuiWindowFlags_NoTitleBar | ImGuiWindowFlags_NoResize);
    ImGui::TextUnformatted("ELM control geometry - offline ImGui specimen");
    ImGui::TextUnformatted("Native button, combo and slider rectangles with runtime font metrics");
    ImGui::Separator();
    const char* header[] = {"Appearance", "Close"};
    const char* footer[] = {"Refresh", "Cancel", "Apply Changes"};
    auto root = ImGui::GetCursorScreenPos();
    actions(810, header, 2);
    ImGui::SetCursorScreenPos(ImVec2(root.x + 14, root.y + 88));
    fields(385, true, false);
    ImGui::SetCursorScreenPos(ImVec2(root.x + 424, root.y + 88));
    fields(385, false, false);
    ImGui::SetCursorScreenPos(ImVec2(root.x + 14, root.y + 185));
    fields(245, false, true);
    ImGui::SetCursorScreenPos(ImVec2(root.x + 14, root.y + 257));
    actions(800, footer, 3);
    if (!render) {
        ImGui::SetCursorScreenPos(ImVec2(root.x + 14, root.y + 315));
        actions(std::max(205.f, button_width(footer[2])), footer, 3);
    }
    ImGui::End();
    ImGui::PopFont();
    ImGui::Render();
    auto* frames = ImGui::GetDrawData();
    harness::update_textures(frames);
    if (render) {
        harness::Picture pic;
        pic.resize(930, 480);
        for (size_t i = 0; i < pic.px.size(); i += 4) {
            pic.px[i] = 19;
            pic.px[i+1] = 24;
            pic.px[i+2] = 36;
            pic.px[i+3] = 255;
        }
        harness::rasterise(pic, frames);
        verify(harness::write_png(output, pic.w, pic.h, pic.px.data()), "offline evidence saved");
    }
}
}

int main(int argc, char** argv) {
    if (argc != 3) return 2;
    ImGui::CreateContext();
    auto& io = ImGui::GetIO();
    io.IniFilename = nullptr;
    io.BackendFlags |= ImGuiBackendFlags_RendererHasTextures;
    if (!io.Fonts->AddFontFromFileTTF(argv[1], 19.0f)) return 3;
    colors(ImGui::GetStyle());
    for (float font : {13.f, 16.f, 19.f, 21.f, 23.f, 26.f, 31.f, 36.f})
        frame(font, 1, false, "");
    frame(21, 1, true, argv[2]);
    banner_layers(0.75f);
    banner_layers(1.0f);
    ImGui::DestroyContext();
    std::printf("Dear ImGui %s: %d rectangle and text checks, %d failures\n", IMGUI_VERSION, checked, failures);
    return failures == 0 ? 0 : 1;
}
