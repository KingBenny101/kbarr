package handlers

import (
	"context"
	"fmt"
	"log/slog"
	"strconv"
	"time"

	"github.com/danielgtaylor/huma/v2"
	"github.com/kingbenny101/kbarr/internal/core/clients"
	"github.com/kingbenny101/kbarr/internal/core/db"
	"github.com/kingbenny101/kbarr/internal/models"
	"github.com/kingbenny101/kbarr/internal/naming"
)

// AddRequestInput is the payload for POST /api/request.
// Body: { "title": "anime title" }
// Resolves the title to an AniDB ID via kbarr's search index, then adds the
// anime to the library with episode monitors.
type AddRequestInput struct {
	Body AddRequestRequest
}

type AddRequestRequest struct {
	Title string `json:"title" doc:"Anime title to request" example:"Frieren: Beyond Journey's End"`
}

type AddRequestOutput struct {
	Body AddRequestResponse
}

type AddRequestResponse struct {
	Message  string `json:"message" example:"Media added successfully!"`
	SourceID string `json:"source_id" doc:"Resolved AniDB ID" example:"16553"`
	Title    string `json:"title" doc:"Resolved anime title" example:"Frieren: Beyond Journey's End"`
	Added    bool   `json:"added" doc:"Whether the media was newly added (false if already in library)"`
}

// AddRequest resolves a title to an AniDB ID via kbarr search, then adds it to
// the library. If the anime is already in the library, it returns added=false
// without creating duplicates.
func AddRequest(mc *clients.MetadataClient) func(context.Context, *AddRequestInput) (*AddRequestOutput, error) {
	return func(ctx context.Context, input *AddRequestInput) (*AddRequestOutput, error) {
		title := input.Body.Title
		if title == "" {
			return nil, huma.Error422UnprocessableEntity("title is required", nil)
		}

		slog.Info("AddRequest called", "title", title)

		ctx, cancel := context.WithTimeout(ctx, 60*time.Second)
		defer cancel()

		// Step 1: Search kbarr for the title to resolve an AniDB ID.
		results, err := mc.SearchTitles(ctx, title)
		if err != nil {
			slog.Warn("AddRequest: search failed", "title", title, "error", err)
			return nil, huma.Error502BadGateway("failed to search kbarr — check your metadata source settings", err)
		}
		if len(results) == 0 {
			return nil, huma.Error404NotFound(fmt.Sprintf("no anime matching %q found in kbarr", title), nil)
		}

		// Pick the best match.
		best := results[0]
		slog.Info("AddRequest: resolved title", "title", title, "source", best.Source, "source_id", best.SourceID, "matched_title", best.Title)

		// Step 2: Check if already in library.
		exists, err := db.CheckMediaExists(best.Source, best.SourceID)
		if err != nil {
			slog.Error("AddRequest: failed to check media existence", "error", err)
			return nil, huma.Error500InternalServerError("failed to check media existence", err)
		}
		if exists {
			slog.Info("AddRequest: media already in library", "source_id", best.SourceID)
			return &AddRequestOutput{Body: AddRequestResponse{
				Message:  "Media already exists in library!",
				SourceID: best.SourceID,
				Title:    best.Title,
				Added:    false,
			}}, nil
		}

		// Step 3: Add media with full metadata + episode monitors.
		prepared, err := mc.Prepare(ctx, best.Source, best.SourceID, best.Title, 0, false)
		if err != nil {
			slog.Error("AddRequest: failed to fetch anime details", "error", err)
			return nil, huma.Error502BadGateway("failed to fetch anime details — check your metadata source settings", err)
		}

		detailed := toDetailedModel(prepared, 0)

		var monitors []models.Monitor
		for _, ep := range prepared.Episodes {
			if ep.Type != 1 {
				continue
			}
			epNum, err := strconv.Atoi(ep.Number)
			if err != nil {
				continue
			}
			monitors = append(monitors, models.Monitor{
				Title:         prepared.Title,
				EpisodeTitle:  ep.Title,
				Season:        1,
				EpisodeNumber: epNum,
				IsEpisode:     true,
				IsSeason:      false,
				Source:        ep.Source,
				ExternalID:    ep.ExternalID,
				Status:        "unmonitored",
				Monitored:     true,
			})
		}

		if len(monitors) > 0 {
			monitors = append(monitors, models.Monitor{
				Title:      prepared.Title,
				Season:     1,
				IsSeason:   true,
				Source:     prepared.Source,
				ExternalID: prepared.SourceID,
				Monitored:  true,
			})
		}

		media := models.Media{
			Title:     prepared.Title,
			Source:    prepared.Source,
			SourceID:  prepared.SourceID,
			PosterURL: prepared.PosterURL,
			IsNSFW:    prepared.IsNSFW,
		}
		media.MediaFolder = naming.SanitizeFilename(media.Title)

		id, err := db.AddMediaWithMonitors(media, detailed, monitors)
		if err != nil {
			slog.Error("AddRequest: failed to save media", "title", prepared.Title, "error", err)
			return nil, huma.Error500InternalServerError("failed to save media", err)
		}
		slog.Info("AddRequest: media added", "id", id, "title", prepared.Title, "monitors", len(monitors))

		return &AddRequestOutput{Body: AddRequestResponse{
			Message:  "Media added successfully!",
			SourceID: best.SourceID,
			Title:    best.Title,
			Added:    true,
		}}, nil
	}
}
