extends SceneTree

func _initialize() -> void:
    call_deferred("_capture")

func _capture() -> void:
    await process_frame
    change_scene_to_file("res://Scene.tscn")
    await process_frame
    await RenderingServer.frame_post_draw
    root.get_texture().get_image().save_png(OS.get_cmdline_user_args()[0])
    quit()
