SELECT 'CREATE DATABASE packmate_users_db' WHERE NOT EXISTS (SELECT FROM pg_database WHERE datname = 'packmate_users_db')\gexec
SELECT 'CREATE DATABASE packmate_trips_db' WHERE NOT EXISTS (SELECT FROM pg_database WHERE datname = 'packmate_trips_db')\gexec
SELECT 'CREATE DATABASE packmate_trip_items_db' WHERE NOT EXISTS (SELECT FROM pg_database WHERE datname = 'packmate_trip_items_db')\gexec
SELECT 'CREATE DATABASE packmate_presets_db' WHERE NOT EXISTS (SELECT FROM pg_database WHERE datname = 'packmate_presets_db')\gexec
SELECT 'CREATE DATABASE packmate_notifications_db' WHERE NOT EXISTS (SELECT FROM pg_database WHERE datname = 'packmate_notifications_db')\gexec
SELECT 'CREATE DATABASE packmate_feedback_db' WHERE NOT EXISTS (SELECT FROM pg_database WHERE datname = 'packmate_feedback_db')\gexec
SELECT 'CREATE DATABASE packmate_ai_db' WHERE NOT EXISTS (SELECT FROM pg_database WHERE datname = 'packmate_ai_db')\gexec
SELECT 'CREATE DATABASE packmate_subscriptions_db' WHERE NOT EXISTS (SELECT FROM pg_database WHERE datname = 'packmate_subscriptions_db')\gexec


